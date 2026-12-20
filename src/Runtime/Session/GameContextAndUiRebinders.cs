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

    private static readonly Action<NRelicInventory>? RelicDisconnectAction =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "DisconnectPlayerEvents", Type.EmptyTypes) is MethodInfo mi1
            ? (Action<NRelicInventory>)Delegate.CreateDelegate(typeof(Action<NRelicInventory>), mi1)
            : null;

    private static readonly Action<NRelicInventory>? RelicConnectAction =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "ConnectPlayerEvents", Type.EmptyTypes) is MethodInfo mi2
            ? (Action<NRelicInventory>)Delegate.CreateDelegate(typeof(Action<NRelicInventory>), mi2)
            : null;

    private static readonly Action<NRelicInventory, RelicModel, bool, int>? RelicAddAction =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "Add", new[] { typeof(RelicModel), typeof(bool), typeof(int) }) is MethodInfo mi3
            ? (Action<NRelicInventory, RelicModel, bool, int>)Delegate.CreateDelegate(typeof(Action<NRelicInventory, RelicModel, bool, int>), mi3)
            : null;

    private static readonly Action<NRelicInventory>? RelicUpdateNavAction =
        ReflectionCache.GetMethod(typeof(NRelicInventory), "UpdateNavigationAfterOneFrame", Type.EmptyTypes) is MethodInfo mi4
            ? (Action<NRelicInventory>)Delegate.CreateDelegate(typeof(Action<NRelicInventory>), mi4)
            : null;

    private static readonly AccessTools.FieldRef<NPotionContainer, List<NPotionHolder>>? PotionHoldersListRef =
        ReflectionCache.GetFieldRef<NPotionContainer, List<NPotionHolder>>("_holders");

    private static readonly AccessTools.FieldRef<NPotionContainer, NPotionHolder?>? FocusedPotionHolderRef =
        ReflectionCache.GetFieldRef<NPotionContainer, NPotionHolder?>("_focusedHolder");

    private static readonly AccessTools.FieldRef<NPotionContainer, Player?>? PotionPlayerRef =
        ReflectionCache.GetFieldRef<NPotionContainer, Player?>("_player");

    private static readonly AccessTools.FieldRef<NPotionContainer, Control?>? PotionHoldersParentRef =
        ReflectionCache.GetFieldRef<NPotionContainer, Control?>("_potionHolders");

    private static readonly Action<NPotionContainer>? PotionDisconnectAction =
        ReflectionCache.GetMethod(typeof(NPotionContainer), "DisconnectPlayerEvents", Type.EmptyTypes) is MethodInfo mi5
            ? (Action<NPotionContainer>)Delegate.CreateDelegate(typeof(Action<NPotionContainer>), mi5)
            : null;

    private static readonly Action<NPotionContainer>? PotionConnectAction =
        ReflectionCache.GetMethod(typeof(NPotionContainer), "ConnectPlayerEvents", Type.EmptyTypes) is MethodInfo mi6
            ? (Action<NPotionContainer>)Delegate.CreateDelegate(typeof(Action<NPotionContainer>), mi6)
            : null;

    private readonly Dictionary<ulong, List<NRelicInventoryHolder>> _relicCache = new();
    private readonly Dictionary<ulong, List<NPotionHolder>> _potionCache = new();
    // 复用遗物模型复用池字典，消除每次切角色时的临时 Dictionary 分配
    private readonly Dictionary<RelicModel, NRelicInventoryHolder> _relicModelPool = new();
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
        if (activeList == null || RelicPlayerRef == null || RelicDisconnectAction == null
            || RelicConnectAction == null || RelicAddAction == null)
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
        RelicDisconnectAction(relicInv);
        RelicPlayerRef(relicInv) = nextPlayer;
        RelicConnectAction(relicInv);

        _relicModelPool.Clear();
        bool hasPool = false;
        if (_relicCache.Remove(nextPlayer.NetId, out List<NRelicInventoryHolder>? cached))
        {
            hasPool = true;
            for (int i = 0; i < cached.Count; i++)
            {
                NRelicInventoryHolder h = cached[i];
                if (GodotObject.IsInstanceValid(h) && h.Relic?.Model != null && !_relicModelPool.ContainsKey(h.Relic.Model))
                {
                    _relicModelPool[h.Relic.Model] = h;
                }
                else if (GodotObject.IsInstanceValid(h))
                {
                    h.QueueFree();
                }
            }
        }

        foreach (RelicModel relic in nextPlayer.Relics)
        {
            if (hasPool && _relicModelPool.Remove(relic, out NRelicInventoryHolder? reused))
            {
                activeList.Add(reused);
                relicInv.AddChild(reused);
            }
            else
            {
                RelicAddAction(relicInv, relic, true, -1);
            }
        }

        if (hasPool)
        {
            foreach (NRelicInventoryHolder stale in _relicModelPool.Values)
            {
                if (GodotObject.IsInstanceValid(stale))
                {
                    stale.QueueFree();
                }
            }

            _relicModelPool.Clear();
        }

        RelicUpdateNavAction?.Invoke(relicInv);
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
            || PotionPlayerRef == null || PotionDisconnectAction == null || PotionConnectAction == null)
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
            PotionDisconnectAction(container);
            PotionPlayerRef(container) = nextPlayer;
            PotionConnectAction(container);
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
    private static readonly object?[] EndTurnEnabledArgs = EndTurnEnabledBoxed != null ? new[] { EndTurnEnabledBoxed } : Array.Empty<object?>();
    private static readonly object?[] EndTurnDisabledArgs = EndTurnDisabledBoxed != null ? new[] { EndTurnDisabledBoxed } : Array.Empty<object?>();
    private static string? _lastEndTurnLabelText;

    private static object? CreateEndTurnStateBoxed(int rawValue)
    {
        ParameterInfo[]? parameters = EndTurnSetStateMethod?.GetParameters();
        return parameters != null && parameters.Length == 1 && parameters[0].ParameterType.IsEnum
            ? Enum.ToObject(parameters[0].ParameterType, rawValue)
            : null;
    }

    private static readonly Action<NEndTurnButton>? EndTurnPulseAction =
        ReflectionCache.GetMethod(typeof(NEndTurnButton), "StartOrStopPulseVfx", Type.EmptyTypes) is MethodInfo pulseMi
            ? (Action<NEndTurnButton>)Delegate.CreateDelegate(typeof(Action<NEndTurnButton>), pulseMi)
            : null;

    private static readonly Action<CombatManager, bool>? PlayerActionsDisabledSetAction =
        AccessTools.PropertySetter(typeof(CombatManager), "PlayerActionsDisabled") is MethodInfo padMi
            ? (Action<CombatManager, bool>)Delegate.CreateDelegate(typeof(Action<CombatManager, bool>), padMi)
            : null;

    private readonly Dictionary<ulong, NEnergyCounter> _energyCounters = new();
    private readonly Dictionary<CardModel, NCard> _handCardCache = new();
    // 复用手牌子节点临时列表，消除每次切角色重建手牌时的 List 分配
    private readonly List<Node> _existingHandChildren = new();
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
        _lastEndTurnLabelText = null;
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
            _combatUi != null && GodotObject.IsInstanceValid(_combatUi) && HandSelectionBridge.HasPendingSelection(_combatUi.Hand));
    }

    public void Clear()
    {
        UnbindHand();
        HandSelectionBridge.Reset();
        ClearHandCardCache();
        _energyCounters.Clear();
        _lastBoundNetId = 0UL;
        _wasInHandSelection = false;
        _lastEndTurnLabelText = null;
        _combatUi = null;
        SwitchGuard.UnregisterLiveProbe(SwitchGuard.CardDrag);
        SwitchGuard.UnregisterLiveProbe(SwitchGuard.CardSelectOpen);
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

    /// <summary>
    /// 在回合初后台槽位抽牌时直接缓存原版已实例化的 NCard，避免先 QueueFree 销毁、
    /// 切到队友时再重新 NCard.Create 导致的双倍 PackedScene 实例化卡顿。
    /// </summary>
    public bool TryCacheBackgroundHandCard(NCard card)
    {
        if (_combatUi == null || !GodotObject.IsInstanceValid(_combatUi) || card == null || !GodotObject.IsInstanceValid(card))
        {
            return false;
        }

        CardModel? model = card.Model;
        if (model == null || _handCardCache.ContainsKey(model))
        {
            return false;
        }

        card.GetParent()?.RemoveChild(card);
        _handCardCache[model] = card;
        return true;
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
        bool inSelection = hand != null && GodotObject.IsInstanceValid(hand) && HandSelectionBridge.HasPendingSelection(hand);
        if (inSelection)
        {
            _wasInHandSelection = true;
            return;
        }

        // 仅当手牌选牌任务真正完成退出时才延迟一帧恢复前景槽位，避免在 AfterCardsSelected 内部同步重入拆手牌
        if (_wasInHandSelection)
        {
            _wasInHandSelection = false;
            HandSelectionBridge.Reset();
            Callable.From(() =>
            {
                if (!SoloSession.IsActive)
                {
                    return;
                }

                SwitchGuard.NotifyFlowBlock(SwitchGuard.CardSelectOpen, false);
                SwitchGuard.ReevaluatePending();
                ControlAuthority.PopForeground(ForegroundSource.HandSelection);
            }).CallDeferred();
        }
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_combatUi == null || !GodotObject.IsInstanceValid(_combatUi) || !_combatUi.IsInsideTree() || StateRef == null)
        {
            return false;
        }

        if (!CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsStarting)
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
        bool suspendedOtherSelection = HandSelectionBridge.OwnerNetId != 0UL && HandSelectionBridge.OwnerNetId != player.NetId;
        if (PlayerActionsDisabledSetAction != null)
        {
            bool shouldDisableActions = isReady || allReady || !player.Creature.IsAlive || suspendedOtherSelection;
            PlayerActionsDisabledSetAction(CombatManager.Instance, shouldDisableActions);
        }

        MegaLabel? label = EndTurnLabelRef?.Invoke(btn);
        if (label != null && GodotObject.IsInstanceValid(label))
        {
            string nextLabelText;
            if (isReady)
            {
                nextLabelText = new LocString("gameplay_ui", "UNDO_END_TURN_BUTTON").GetFormattedText();
            }
            else
            {
                LocString endTurnLoc = new("gameplay_ui", "END_TURN_BUTTON");
                endTurnLoc.Add("turnNumber", player.PlayerCombatState?.TurnNumber ?? 1);
                nextLabelText = endTurnLoc.GetFormattedText();
            }

            // 仅在文案实际变化时触发 SetTextAutoSize，避免切人时无谓的 TextServer 字体重排
            if (!string.Equals(_lastEndTurnLabelText, nextLabelText, StringComparison.Ordinal))
            {
                _lastEndTurnLabelText = nextLabelText;
                label.SetTextAutoSize(nextLabelText);
            }
        }

        if (EndTurnSetStateMethod != null)
        {
            bool canInteract = !allReady && !suspendedOtherSelection && player.Creature.IsAlive && (!isReady || CombatManager.Instance.CanUnEndTurn(player));
            object?[] stateArgs = canInteract ? EndTurnEnabledArgs : EndTurnDisabledArgs;
            if (stateArgs.Length == 1)
            {
                EndTurnSetStateMethod.Invoke(btn, stateArgs);
            }
        }

        EndTurnPulseAction?.Invoke(btn);
    }

    private void RebuildHandForPlayer(NPlayerHand? hand, Player player)
    {
        if (hand == null || !GodotObject.IsInstanceValid(hand) || hand.CardHolderContainer == null)
        {
            return;
        }

        HandSelectionBridge.PrepareBeforeRebuild(hand);

        // 先回收旧手牌的 NCard 到缓存池（修复 holder.Clear() 导致的孤儿节点泄漏，并避免切人重建卡顿）
        _existingHandChildren.Clear();
        int childCount = hand.CardHolderContainer.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            _existingHandChildren.Add(hand.CardHolderContainer.GetChild(i));
        }

        for (int i = 0; i < _existingHandChildren.Count; i++)
        {
            Node node = _existingHandChildren[i];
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
        _existingHandChildren.Clear();

        PlayerCombatState? pcs = player.PlayerCombatState;
        if (pcs == null)
        {
            return;
        }

        foreach (CardModel cardModel in pcs.Hand.Cards)
        {
            if (HandSelectionBridge.IsCardHeldInSelection(hand, player.NetId, cardModel))
            {
                continue;
            }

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

        HandSelectionBridge.ApplyAfterRebuild(hand, player.NetId);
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
    private static bool _runEventsBound;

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

        // 全局实时探测覆盖层弹窗，防止工具箱等选牌弹窗超过 4 秒后被超时兜底误清除
        SwitchGuard.RegisterLiveProbe(SwitchGuard.OverlayModal, () =>
            Patches.UI.OverlaySwitchPolicy.IsBlockingOverlay(MegaCrit.Sts2.Core.Nodes.Screens.Overlays.NOverlayStack.Instance));
        SwitchGuard.RegisterLiveProbe(SwitchGuard.OverlayHardModal, () =>
            Patches.UI.OverlaySwitchPolicy.IsHardBlockingOverlay(MegaCrit.Sts2.Core.Nodes.Screens.Overlays.NOverlayStack.Instance));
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
        ConfigureLocalLoopbackPerformance();
        ControlAuthority.InitializeToFirstSlot();
    }

    /// <summary>
    /// 单机回环模式下所有玩家共享同一内存 RunState，关闭原版跨网同步器、每动作 128KB 校验和序列化与双倍存档回放快照，
    /// 彻底消除进房黑屏期间的卡组销毁重建与 Full GC 卡顿峰值。
    /// </summary>
    internal static void ConfigureLocalLoopbackPerformance()
    {
        RunManager? rm = RunManager.Instance;
        if (rm == null)
        {
            return;
        }

        if (rm.CombatStateSynchronizer != null) rm.CombatStateSynchronizer.IsDisabled = true;
        if (rm.ChecksumTracker != null) rm.ChecksumTracker.IsEnabled = false;
        if (rm.CombatReplayWriter != null) rm.CombatReplayWriter.IsEnabled = false;

        if (!_runEventsBound)
        {
            _runEventsBound = true;
            rm.RoomExited += OnRoomExited;
        }
    }

    private static void OnRoomExited()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        // 旧房间退出后立即解绑所有房间级 UI 适配器，避免新房间黑屏初始化切换槽位时误重绑已退出的旧房间节点
        EventRoomAdapter.Clear();
        RestSiteRoomAdapter.Clear();
        MerchantInventoryAdapter.Clear();
        if (!CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsStarting)
        {
            CombatUiAdapter.Clear();
        }

        SequenceCoordinator.Abort("room-exited");
        ControlAuthority.SwitchToFirstAliveSlot(SwitchReason.Restore);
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

        if (_runEventsBound)
        {
            _runEventsBound = false;
            if (RunManager.Instance != null)
            {
                RunManager.Instance.RoomExited -= OnRoomExited;
            }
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
        // CMB-08 (Hook.BeforeSideTurnStart) 已在抽牌前切回首位行动角色；
        // TurnStarted 在回合初遗物/注能触发选牌之后才发射，此处不再二次强制切回 P1，避免抢夺选牌角色视角。
        if (!SoloSession.IsActive || CombatManager.Instance.IsEnemyTurnStarted || ControlAuthority.CurrentSlot != null)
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
