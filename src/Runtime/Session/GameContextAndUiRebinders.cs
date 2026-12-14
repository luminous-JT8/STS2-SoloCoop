using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Common;
using SoloCoop.UI.GhostHands;
using SoloCoop.UI.PartyHud;
using SoloCoop.UI.Sequence;
using SoloCoop.UI.SquadOverview;

namespace SoloCoop.Runtime.Session;

internal sealed class GamePlayerView : IPlayerView
{
    public GamePlayerView(Player player)
    {
        Player = player;
    }

    public Player Player { get; }
    public ulong NetId => Player.NetId;
    public string CharacterId => Player.Character?.Id.Entry ?? string.Empty;
    public bool IsAlive => Player.Creature != null && Player.Creature.IsAlive;
}

internal sealed class GameLocalContextAdapter : ILocalContextAdapter
{
    public ulong? GetNetId() => LocalContext.NetId;
    public void SetNetId(ulong netId) => LocalContext.NetId = netId;
}

/// <summary>
/// Rebinds NTopBar widgets (HP, Gold, Portrait, Deck, Potions) when ControlAuthority switches slots.
/// </summary>
internal sealed class TopBarRebindAdapter : IRebindAdapter
{
    private static readonly AccessTools.FieldRef<NTopBar, Player?> PlayerRef =
        ReflectionCache.GetFieldRef<NTopBar, Player?>("_player")!;

    private static readonly AccessTools.FieldRef<NRelicInventory, List<NRelicInventoryHolder>>? RelicNodesRef =
        ReflectionCache.GetFieldRef<NRelicInventory, List<NRelicInventoryHolder>>("_relicNodes");

    private static readonly AccessTools.FieldRef<NRelicInventory, Player?>? RelicPlayerRef =
        ReflectionCache.GetFieldRef<NRelicInventory, Player?>("_player");

    private static readonly MethodInfo? RelicDisconnectMethod =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "DisconnectPlayerEvents", Type.EmptyTypes);

    private static readonly MethodInfo? RelicConnectMethod =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "ConnectPlayerEvents", Type.EmptyTypes);

    private static readonly MethodInfo? RelicAddMethod =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "Add", new[] { typeof(RelicModel), typeof(bool), typeof(int) });

    private static readonly MethodInfo? RelicUpdateNavMethod =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "UpdateNavigationAfterOneFrame", Type.EmptyTypes);

    private static readonly AccessTools.FieldRef<NPotionContainer, List<NPotionHolder>>? PotionHoldersListRef =
        ReflectionCache.GetFieldRef<NPotionContainer, List<NPotionHolder>>("_holders");

    private static readonly AccessTools.FieldRef<NPotionContainer, NPotionHolder?>? FocusedPotionHolderRef =
        ReflectionCache.GetFieldRef<NPotionContainer, NPotionHolder?>("_focusedHolder");

    private static readonly AccessTools.FieldRef<NPotionContainer, Player?>? PotionPlayerRef =
        ReflectionCache.GetFieldRef<NPotionContainer, Player?>("_player");

    private static readonly AccessTools.FieldRef<NPotionContainer, Control?>? PotionHoldersParentRef =
        ReflectionCache.GetFieldRef<NPotionContainer, Control?>("_potionHolders");

    private static readonly MethodInfo? PotionDisconnectMethod =
        ReflectionCache.GetMethod(typeof(NPotionContainer), "DisconnectPlayerEvents", Type.EmptyTypes);

    private static readonly MethodInfo? PotionConnectMethod =
        ReflectionCache.GetMethod(typeof(NPotionContainer), "ConnectPlayerEvents", Type.EmptyTypes);

    private readonly Dictionary<ulong, List<NRelicInventoryHolder>> _relicCache = new();
    private readonly Dictionary<ulong, List<NPotionHolder>> _potionCache = new();
    private NTopBar? _topBar;
    private IRunState? _runState;
    private ulong _lastBoundNetId;

    public string Key => "TopBar";

    public void Bind(NTopBar topBar, IRunState runState)
    {
        ReleaseCachedNodes();
        _topBar = topBar;
        _runState = runState;
        _lastBoundNetId = 0UL;
    }

    public void Clear()
    {
        ReleaseCachedNodes();
        _topBar = null;
        _runState = null;
        _lastBoundNetId = 0UL;
    }

    private void ReleaseCachedNodes()
    {
        foreach (List<NRelicInventoryHolder> list in _relicCache.Values)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (GodotObject.IsInstanceValid(list[i]) && !list[i].IsInsideTree())
                {
                    list[i].QueueFree();
                }
            }
        }

        _relicCache.Clear();

        foreach (List<NPotionHolder> list in _potionCache.Values)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (GodotObject.IsInstanceValid(list[i]) && !list[i].IsInsideTree())
                {
                    list[i].QueueFree();
                }
            }
        }

        _potionCache.Clear();
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_topBar == null || !GodotObject.IsInstanceValid(_topBar) || _runState == null)
        {
            return false;
        }

        Player? player = _runState.GetPlayer(targetNetId);
        if (player == null)
        {
            return false;
        }

        if (PlayerRef != null)
        {
            PlayerRef(_topBar) = player;
        }

        if (_lastBoundNetId == targetNetId)
        {
            return true;
        }

        ulong prevNetId = _lastBoundNetId;
        _lastBoundNetId = targetNetId;
        NTopBar topBar = _topBar;
        IRunState runState = _runState;

        topBar.Deck.Initialize(player);
        topBar.Gold.Initialize(player);
        topBar.Hp.Initialize(player);
        topBar.Portrait.Initialize(player);
        CapstoneScreenRebinder.SyncWithPlayer(topBar, player);

        SwitchPotionContainer(topBar.PotionContainer, runState, prevNetId, player);

        if (runState is RunState concreteRun && NRun.Instance?.GlobalUi?.RelicInventory is NRelicInventory relicInv && GodotObject.IsInstanceValid(relicInv))
        {
            SwitchRelicInventory(relicInv, concreteRun, prevNetId, player);
        }

        return true;
    }

    private void SwitchRelicInventory(NRelicInventory relicInv, RunState concreteRun, ulong prevNetId, Player nextPlayer)
    {
        float prevBottomY = relicInv.GetBottomOfInventory().Y;
        List<NRelicInventoryHolder>? activeList = RelicNodesRef?.Invoke(relicInv);
        if (activeList == null || RelicPlayerRef == null || RelicDisconnectMethod == null
            || RelicConnectMethod == null || RelicAddMethod == null)
        {
            ResetRelicInventory(relicInv);
            relicInv.Initialize(concreteRun);
            return;
        }

        ulong stashNetId = prevNetId != 0UL ? prevNetId : (RelicPlayerRef(relicInv)?.NetId ?? 0UL);
        if (stashNetId != 0UL && activeList.Count > 0)
        {
            List<NRelicInventoryHolder> stash = new(activeList.Count);
            for (int i = 0; i < activeList.Count; i++)
            {
                NRelicInventoryHolder holder = activeList[i];
                if (GodotObject.IsInstanceValid(holder))
                {
                    holder.GetParent()?.RemoveChild(holder);
                    stash.Add(holder);
                }
            }

            _relicCache[stashNetId] = stash;
        }
        else
        {
            ResetRelicInventory(relicInv);
        }

        activeList.Clear();
        RelicDisconnectMethod.Invoke(relicInv, null);
        RelicPlayerRef(relicInv) = nextPlayer;
        RelicConnectMethod.Invoke(relicInv, null);

        Dictionary<RelicModel, NRelicInventoryHolder>? pooledByModel = null;
        if (_relicCache.Remove(nextPlayer.NetId, out List<NRelicInventoryHolder>? cached))
        {
            pooledByModel = new Dictionary<RelicModel, NRelicInventoryHolder>(cached.Count);
            for (int i = 0; i < cached.Count; i++)
            {
                NRelicInventoryHolder h = cached[i];
                if (GodotObject.IsInstanceValid(h) && h.Relic?.Model != null && !pooledByModel.ContainsKey(h.Relic.Model))
                {
                    pooledByModel[h.Relic.Model] = h;
                }
                else if (GodotObject.IsInstanceValid(h))
                {
                    h.QueueFree();
                }
            }
        }

        foreach (RelicModel relic in nextPlayer.Relics)
        {
            if (pooledByModel != null && pooledByModel.Remove(relic, out NRelicInventoryHolder? reused))
            {
                activeList.Add(reused);
                relicInv.AddChild(reused);
            }
            else
            {
                RelicAddMethod.Invoke(relicInv, new object[] { relic, true, -1 });
            }
        }

        if (pooledByModel != null)
        {
            foreach (NRelicInventoryHolder stale in pooledByModel.Values)
            {
                if (GodotObject.IsInstanceValid(stale))
                {
                    stale.QueueFree();
                }
            }
        }

        RelicUpdateNavMethod?.Invoke(relicInv, null);
        // 仅在遗物栏底部边界实际发生跨行变化时发射信号，避免每次切视角都拉起原版异步帧重排任务
        if (Mathf.Abs(relicInv.GetBottomOfInventory().Y - prevBottomY) > 0.5f)
        {
            relicInv.EmitSignal(NRelicInventory.SignalName.RelicsChanged);
        }
    }

    private void SwitchPotionContainer(NPotionContainer? container, IRunState runState, ulong prevNetId, Player nextPlayer)
    {
        if (container == null || !GodotObject.IsInstanceValid(container))
        {
            return;
        }

        if (FocusedPotionHolderRef != null)
        {
            FocusedPotionHolderRef(container) = null;
        }

        List<NPotionHolder>? activeHolders = PotionHoldersListRef?.Invoke(container);
        Control? holdersParent = PotionHoldersParentRef?.Invoke(container);
        if (activeHolders == null || holdersParent == null || !GodotObject.IsInstanceValid(holdersParent)
            || PotionPlayerRef == null || PotionDisconnectMethod == null || PotionConnectMethod == null)
        {
            ResetPotionContainer(container);
            container.Initialize(runState);
            return;
        }

        ulong stashNetId = prevNetId != 0UL ? prevNetId : (PotionPlayerRef(container)?.NetId ?? 0UL);
        if (stashNetId != 0UL && activeHolders.Count > 0)
        {
            List<NPotionHolder> stash = new(activeHolders.Count);
            for (int i = 0; i < activeHolders.Count; i++)
            {
                NPotionHolder h = activeHolders[i];
                if (GodotObject.IsInstanceValid(h))
                {
                    h.GetParent()?.RemoveChild(h);
                    stash.Add(h);
                }
            }

            _potionCache[stashNetId] = stash;
        }
        else
        {
            ResetPotionContainer(container);
        }

        activeHolders.Clear();

        if (_potionCache.Remove(nextPlayer.NetId, out List<NPotionHolder>? cached) && MatchesPotionSlots(cached, nextPlayer))
        {
            PotionDisconnectMethod.Invoke(container, null);
            PotionPlayerRef(container) = nextPlayer;
            PotionConnectMethod.Invoke(container, null);
            for (int i = 0; i < cached.Count; i++)
            {
                activeHolders.Add(cached[i]);
                holdersParent.AddChild(cached[i]);
            }

            return;
        }

        if (cached != null)
        {
            for (int i = 0; i < cached.Count; i++)
            {
                if (GodotObject.IsInstanceValid(cached[i]))
                {
                    cached[i].QueueFree();
                }
            }
        }

        container.Initialize(runState);
    }

    private static bool MatchesPotionSlots(List<NPotionHolder> holders, Player player)
    {
        if (holders.Count != player.MaxPotionCount || holders.Count != player.PotionSlots.Count)
        {
            return false;
        }

        for (int i = 0; i < holders.Count; i++)
        {
            NPotionHolder h = holders[i];
            if (!GodotObject.IsInstanceValid(h))
            {
                return false;
            }

            if (!ReferenceEquals(h.Potion?.Model, player.PotionSlots[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static void ResetRelicInventory(NRelicInventory relicInv)
    {
        List<NRelicInventoryHolder>? list = RelicNodesRef?.Invoke(relicInv);
        list?.Clear();

        List<Node> children = new();
        foreach (Node child in relicInv.GetChildren())
        {
            children.Add(child);
        }

        for (int i = 0; i < children.Count; i++)
        {
            Node child = children[i];
            relicInv.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static void ResetPotionContainer(NPotionContainer? container)
    {
        if (container == null || !GodotObject.IsInstanceValid(container))
        {
            return;
        }

        if (FocusedPotionHolderRef != null)
        {
            FocusedPotionHolderRef(container) = null;
        }

        List<NPotionHolder>? holders = PotionHoldersListRef?.Invoke(container);
        if (holders == null)
        {
            return;
        }

        for (int i = 0; i < holders.Count; i++)
        {
            NPotionHolder holder = holders[i];
            if (GodotObject.IsInstanceValid(holder))
            {
                holder.GetParent()?.RemoveChild(holder);
                holder.QueueFree();
            }
        }

        holders.Clear();
    }
}

/// <summary>
/// Rebinds NCombatUi widgets (Piles, StarCounter, EnergyCounter, EndTurnButton) when ControlAuthority switches slots.
/// </summary>
internal sealed class CombatUiRebindAdapter : IRebindAdapter
{
    private static readonly AccessTools.FieldRef<NCombatUi, CombatState>? StateRef =
        ReflectionCache.GetFieldRef<NCombatUi, CombatState>("_state");

    private static readonly AccessTools.FieldRef<NCombatUi, NCombatPilesContainer>? PilesRef =
        ReflectionCache.GetFieldRef<NCombatUi, NCombatPilesContainer>("_combatPilesContainer");

    private static readonly AccessTools.FieldRef<NCombatUi, NStarCounter>? StarRef =
        ReflectionCache.GetFieldRef<NCombatUi, NStarCounter>("_starCounter");

    private static readonly AccessTools.FieldRef<NCombatUi, NEnergyCounter>? EnergyRef =
        ReflectionCache.GetFieldRef<NCombatUi, NEnergyCounter>("_energyCounter");

    private static readonly AccessTools.FieldRef<NEnergyCounter, Player?>? EnergyPlayerRef =
        ReflectionCache.GetFieldRef<NEnergyCounter, Player?>("_player");

    private static readonly AccessTools.FieldRef<NEndTurnButton, CardPile?>? EndTurnHandRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, CardPile?>("_playerHand");

    private static readonly AccessTools.FieldRef<NEndTurnButton, MegaLabel>? EndTurnLabelRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, MegaLabel>("_label");

    private static readonly AccessTools.FieldRef<NEndTurnButton, NMultiplayerVoteContainer>? EndTurnIconsRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, NMultiplayerVoteContainer>("_playerIconContainer");

    private static readonly FieldInfo? EndTurnStateField =
        AccessTools.Field(typeof(NEndTurnButton), "_state");

    private static readonly MethodInfo? EndTurnSetStateMethod =
        AccessTools.Method(typeof(NEndTurnButton), "SetState");

    private static readonly object? EndTurnEnabledBoxed = CreateEndTurnStateBoxed(0);
    private static readonly object? EndTurnDisabledBoxed = CreateEndTurnStateBoxed(1);

    private static object? CreateEndTurnStateBoxed(int rawValue)
    {
        ParameterInfo[]? parameters = EndTurnSetStateMethod?.GetParameters();
        return parameters != null && parameters.Length == 1 && parameters[0].ParameterType.IsEnum
            ? Enum.ToObject(parameters[0].ParameterType, rawValue)
            : null;
    }

    private static readonly MethodInfo? EndTurnPulseMethod =
        ReflectionCache.GetMethod(typeof(NEndTurnButton), "StartOrStopPulseVfx", Type.EmptyTypes);

    private static readonly MethodInfo? PlayerActionsDisabledSetter =
        AccessTools.PropertySetter(typeof(CombatManager), "PlayerActionsDisabled");

    private readonly Dictionary<ulong, NEnergyCounter> _energyCounters = new();
    private readonly Dictionary<CardModel, NCard> _handCardCache = new();
    private NCombatUi? _combatUi;
    private NPlayerHand? _boundHand;
    private ulong _lastBoundNetId;
    private bool _wasInHandSelection;

    public string Key => "CombatUi";
    public NPlayerHand? ActiveHand => _combatUi != null && GodotObject.IsInstanceValid(_combatUi) ? _combatUi.Hand : null;

    public void Bind(NCombatUi combatUi)
    {
        UnbindHand();
        ClearHandCardCache();
        _energyCounters.Clear();
        _lastBoundNetId = 0UL;
        _wasInHandSelection = false;
        _combatUi = combatUi;
        _boundHand = combatUi.Hand;
        if (_boundHand != null && GodotObject.IsInstanceValid(_boundHand))
        {
            _boundHand.ModeChanged += OnHandModeChanged;
        }

        // 复用原版初始能量球，保留开场 AnimIn 动画并登记所属 NetId
        if (EnergyRef != null && EnergyPlayerRef != null)
        {
            NEnergyCounter? initialEnergy = EnergyRef(combatUi);
            if (initialEnergy != null && GodotObject.IsInstanceValid(initialEnergy))
            {
                Player? owner = EnergyPlayerRef(initialEnergy);
                if (owner != null)
                {
                    _energyCounters[owner.NetId] = initialEnergy;
                    _lastBoundNetId = owner.NetId;
                }
            }
        }

        SwitchGuard.RegisterLiveProbe(SwitchGuard.CardDrag, () =>
            _combatUi != null && GodotObject.IsInstanceValid(_combatUi) && _combatUi.Hand != null && _combatUi.Hand.InCardPlay);
        SwitchGuard.RegisterLiveProbe(SwitchGuard.CardSelectOpen, () =>
            _combatUi != null && GodotObject.IsInstanceValid(_combatUi) && _combatUi.Hand != null && _combatUi.Hand.IsInCardSelection);
    }

    public void Clear()
    {
        UnbindHand();
        ClearHandCardCache();
        _energyCounters.Clear();
        _lastBoundNetId = 0UL;
        _wasInHandSelection = false;
        _combatUi = null;
        SwitchGuard.ClearLiveProbes();
    }

    public void ClearHandCardCache()
    {
        foreach (NCard card in _handCardCache.Values)
        {
            if (GodotObject.IsInstanceValid(card) && !card.IsInsideTree())
            {
                card.QueueFree();
            }
        }

        _handCardCache.Clear();
    }

    private void UnbindHand()
    {
        if (_boundHand != null && GodotObject.IsInstanceValid(_boundHand))
        {
            _boundHand.ModeChanged -= OnHandModeChanged;
        }

        _boundHand = null;
    }

    private void OnHandModeChanged()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        NPlayerHand? hand = ActiveHand;
        bool inSelection = hand != null && GodotObject.IsInstanceValid(hand) && hand.IsInCardSelection;
        if (inSelection)
        {
            _wasInHandSelection = true;
            return;
        }

        // 仅当真正从手牌选牌态退出时才解锁并恢复前景槽位，避免普通模式切换误弹前景栈
        if (_wasInHandSelection)
        {
            _wasInHandSelection = false;
            SwitchGuard.NotifyFlowBlock(SwitchGuard.CardSelectOpen, false);
            SwitchGuard.ReevaluatePending();
            ControlAuthority.PopForeground(ForegroundSource.HandSelection);
        }
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_combatUi == null || !GodotObject.IsInstanceValid(_combatUi) || StateRef == null)
        {
            return false;
        }

        CombatState? state = StateRef(_combatUi);
        if (state == null)
        {
            return false;
        }

        Player? player = state.GetPlayer(targetNetId);
        if (player == null)
        {
            return false;
        }

        NCombatUi ui = _combatUi;
        if (_lastBoundNetId == targetNetId)
        {
            RebindEndTurnButton(ui.EndTurnButton, state, player);
            return true;
        }

        _lastBoundNetId = targetNetId;
        PilesRef?.Invoke(ui)?.Initialize(player);
        NStarCounter? starCounter = StarRef?.Invoke(ui);
        starCounter?.Initialize(player);
        RebindEndTurnButton(ui.EndTurnButton, state, player);
        SwitchEnergyCounter(ui, starCounter, player);
        RebuildHandForPlayer(ui.Hand, player);
        return true;
    }

    private void SwitchEnergyCounter(NCombatUi ui, NStarCounter? starCounter, Player player)
    {
        if (EnergyRef == null || ui.EnergyCounterContainer == null || !GodotObject.IsInstanceValid(ui.EnergyCounterContainer))
        {
            return;
        }

        if (_energyCounters.TryGetValue(player.NetId, out NEnergyCounter? targetEnergy)
            && !GodotObject.IsInstanceValid(targetEnergy))
        {
            _energyCounters.Remove(player.NetId);
            targetEnergy = null;
        }

        if (targetEnergy == null)
        {
            targetEnergy = NEnergyCounter.Create(player);
            if (targetEnergy != null)
            {
                ui.EnergyCounterContainer.AddChild(targetEnergy);
                _energyCounters[player.NetId] = targetEnergy;
            }
        }

        // 若当前挂着未纳入缓存的旧能量球，先暂移星标并释放旧节点防止叠层
        NEnergyCounter? currentEnergy = EnergyRef(ui);
        if (currentEnergy != null && GodotObject.IsInstanceValid(currentEnergy)
            && currentEnergy != targetEnergy && !_energyCounters.ContainsValue(currentEnergy))
        {
            if (starCounter != null && GodotObject.IsInstanceValid(starCounter) && starCounter.GetParent() == currentEnergy)
            {
                starCounter.Reparent(ui.EnergyCounterContainer);
            }

            currentEnergy.QueueFree();
        }

        if (targetEnergy == null)
        {
            return;
        }

        foreach (KeyValuePair<ulong, NEnergyCounter> kv in _energyCounters)
        {
            if (!GodotObject.IsInstanceValid(kv.Value) || kv.Value == targetEnergy)
            {
                continue;
            }

            kv.Value.Visible = false;
            kv.Value.ProcessMode = Node.ProcessModeEnum.Disabled;
        }

        targetEnergy.Visible = true;
        targetEnergy.ProcessMode = Node.ProcessModeEnum.Inherit;
        targetEnergy.Position = Vector2.Zero;
        EnergyRef(ui) = targetEnergy;

        if (starCounter != null && GodotObject.IsInstanceValid(starCounter) && starCounter.GetParent() != targetEnergy)
        {
            starCounter.Reparent(targetEnergy);
        }
    }

    private static void RebindEndTurnButton(NEndTurnButton? btn, CombatState state, Player player)
    {
        if (btn == null || !GodotObject.IsInstanceValid(btn))
        {
            return;
        }

        bool isReady = CombatManager.Instance.IsPlayerReadyToEndTurn(player);
        bool allReady = CombatManager.Instance.AllPlayersReadyToEndTurn();
        bool isPlayerTurn = state.CurrentSide == CombatSide.Player && CombatManager.Instance.IsInProgress;

        if (EndTurnHandRef != null)
        {
            EndTurnHandRef(btn) = PileType.Hand.GetPile(player);
        }

        EndTurnIconsRef?.Invoke(btn)?.RefreshPlayerVotes(animate: false);

        // NEndTurnButton.State: Enabled = 0, Disabled = 1, Hidden = 2
        // 当按钮尚处于 Hidden（如第 2+ 回合 BeforeSideTurnStart 抽牌前钩子，原版尚未清空上一回合 Ready 列表、
        // 尚未执行 OnTurnStarted 的 Hidden -> Enabled 飞入动画 AnimIn）时，绝不能提前将其改为 Disabled，
        // 否则原版 OnTurnStarted 会因 _state != State.Hidden 跳过 AnimIn() 导致按钮永远停在屏幕外消失！
        int currentBtnState = EndTurnStateField != null ? Convert.ToInt32(EndTurnStateField.GetValue(btn)) : -1;
        if (!isPlayerTurn || currentBtnState == 2)
        {
            return;
        }

        // Sync CombatManager.PlayerActionsDisabled to the newly active slot (not the previous slot).
        if (PlayerActionsDisabledSetter != null)
        {
            bool shouldDisableActions = isReady || allReady || !player.Creature.IsAlive;
            PlayerActionsDisabledSetter.Invoke(CombatManager.Instance, new object[] { shouldDisableActions });
        }

        MegaLabel? label = EndTurnLabelRef?.Invoke(btn);
        if (label != null && GodotObject.IsInstanceValid(label))
        {
            if (isReady)
            {
                label.SetTextAutoSize(new LocString("gameplay_ui", "UNDO_END_TURN_BUTTON").GetFormattedText());
            }
            else
            {
                LocString endTurnLoc = new("gameplay_ui", "END_TURN_BUTTON");
                endTurnLoc.Add("turnNumber", player.PlayerCombatState?.TurnNumber ?? 1);
                label.SetTextAutoSize(endTurnLoc.GetFormattedText());
            }
        }

        if (EndTurnSetStateMethod != null)
        {
            bool canInteract = !allReady && player.Creature.IsAlive && (!isReady || CombatManager.Instance.CanUnEndTurn(player));
            object? stateValue = canInteract ? EndTurnEnabledBoxed : EndTurnDisabledBoxed;
            if (stateValue != null)
            {
                EndTurnSetStateMethod.Invoke(btn, new[] { stateValue });
            }
        }

        EndTurnPulseMethod?.Invoke(btn, null);
    }

    private void RebuildHandForPlayer(NPlayerHand? hand, Player player)
    {
        if (hand == null || !GodotObject.IsInstanceValid(hand) || hand.CardHolderContainer == null)
        {
            return;
        }

        // 先回收旧手牌的 NCard 到缓存池（修复 holder.Clear() 导致的孤儿节点泄漏，并避免切人重建卡顿）
        List<Node> existing = new();
        foreach (Node child in hand.CardHolderContainer.GetChildren())
        {
            existing.Add(child);
        }

        for (int i = 0; i < existing.Count; i++)
        {
            Node node = existing[i];
            if (node is NHandCardHolder holder)
            {
                NCard? cardNode = holder.CardNode;
                CardModel? model = cardNode?.Model;
                holder.Clear();
                if (cardNode != null && GodotObject.IsInstanceValid(cardNode))
                {
                    if (model != null && !_handCardCache.ContainsKey(model))
                    {
                        _handCardCache[model] = cardNode;
                    }
                    else
                    {
                        cardNode.QueueFree();
                    }
                }
            }

            hand.CardHolderContainer.RemoveChild(node);
            node.QueueFree();
        }

        PlayerCombatState? pcs = player.PlayerCombatState;
        if (pcs == null)
        {
            return;
        }

        foreach (CardModel cardModel in pcs.Hand.Cards)
        {
            NCard? cardNode = null;
            if (_handCardCache.Remove(cardModel, out NCard? cached) && GodotObject.IsInstanceValid(cached))
            {
                cached.GetParent()?.RemoveChild(cached);
                cached.Visible = true;
                cached.Modulate = Colors.White;
                cardNode = cached;
            }
            else
            {
                cardNode = NCard.Create(cardModel);
            }

            if (cardNode != null)
            {
                hand.Add(cardNode);
                cardNode.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }
    }
}

/// <summary>
/// Wires game lifecycle events (NTopBar.Initialize, NCombatUi.Activate, RunManager.CleanUp) into Runtime.Session.
/// </summary>
internal static class GameSessionBridge
{
    public static TopBarRebindAdapter TopBarAdapter { get; } = new();
    public static CombatUiRebindAdapter CombatUiAdapter { get; } = new();
    public static RunSynchronizersRebindAdapter RunSynchronizersAdapter { get; } = new();
    public static EventRoomRebindAdapter EventRoomAdapter { get; } = new();
    public static RestSiteRoomRebindAdapter RestSiteRoomAdapter { get; } = new();
    public static MerchantInventoryRebindAdapter MerchantInventoryAdapter { get; } = new();

    private static bool _registered;
    private static bool _combatEventsBound;

    public static void EnsureRegistered()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        ControlAuthority.SetContextAdapter(new GameLocalContextAdapter());
        SynchronizerRegistry.Register(RunSynchronizersAdapter);
        SynchronizerRegistry.Register(TopBarAdapter);
        SynchronizerRegistry.Register(CombatUiAdapter);
        SynchronizerRegistry.Register(EventRoomAdapter);
        SynchronizerRegistry.Register(RestSiteRoomAdapter);
        SynchronizerRegistry.Register(MerchantInventoryAdapter);
    }

    public static void OnTopBarInitialized(NTopBar topBar, IRunState runState)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        EnsureRegistered();

        List<IPlayerView> views = new(runState.Players.Count);
        foreach (Player p in runState.Players)
        {
            views.Add(new GamePlayerView(p));
        }

        SoloSession.AttachPlayers(views);
        TopBarAdapter.Bind(topBar, runState);
        SequenceProgressBar.Attach(topBar);
        GlobalQuickSlBar.Attach(topBar);
        ControlAuthority.InitializeToFirstSlot();
    }

    public static void OnCombatUiActivated(NCombatUi combatUi, CombatState state)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        EnsureRegistered();
        CombatUiAdapter.Bind(combatUi);
        PartyHudStrip.Attach(combatUi, state);
        GhostHandsOverlay.Attach(combatUi, state);
        SquadOverviewPanel.Attach(combatUi, state);

        if (!_combatEventsBound)
        {
            _combatEventsBound = true;
            CombatManager.Instance.TurnStarted += OnTurnStarted;
            CombatManager.Instance.CombatEnded += OnCombatEnded;
        }
    }

    public static void OnEventRoomReady(NEventRoom eventRoom)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        EnsureRegistered();
        EventRoomAdapter.Bind(eventRoom);
    }

    public static void OnRestSiteRoomReady(NRestSiteRoom restSiteRoom)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        EnsureRegistered();
        RestSiteRoomAdapter.Bind(restSiteRoom);
    }

    public static void OnMerchantInventoryInitialized(MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantInventory merchantInventory)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        EnsureRegistered();
        MerchantInventoryAdapter.Bind(merchantInventory);
    }

    public static void OnRunCleanedUp()
    {
        if (_combatEventsBound)
        {
            _combatEventsBound = false;
            CombatManager.Instance.TurnStarted -= OnTurnStarted;
            CombatManager.Instance.CombatEnded -= OnCombatEnded;
        }

        TurnFlowController.Reset();
        SequenceCoordinator.Abort("run-cleanup");
        RewardDedupeGuard.Clear();
        Patches.Rewards.RewardsSet_Offer_Patch.ResetGate();
        EventRoomAdapter.Clear();
        RestSiteRoomAdapter.Clear();
        MerchantInventoryAdapter.Clear();
        TopBarAdapter.Clear();
        CombatUiAdapter.Clear();
        ControlAuthority.Reset();
        SoloSession.End();
    }

    private static void OnTurnStarted(CombatState _)
    {
        if (!SoloSession.IsActive || CombatManager.Instance.IsEnemyTurnStarted)
        {
            return;
        }

        try
        {
            TurnFlowController.OnPlayerTurnStarted();
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"OnTurnStarted handler caught exception (isolated from CombatManager): {ex}");
        }
    }

    private static void OnCombatEnded(MegaCrit.Sts2.Core.Rooms.CombatRoom _)
    {
        try
        {
            TurnFlowController.Reset();
            CombatUiAdapter.ClearHandCardCache();
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"OnCombatEnded handler caught exception: {ex}");
        }
    }
}
