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

    private static readonly AccessTools.FieldRef<NPotionContainer, List<NPotionHolder>>? PotionHoldersListRef =
        ReflectionCache.GetFieldRef<NPotionContainer, List<NPotionHolder>>("_holders");

    private static readonly AccessTools.FieldRef<NPotionContainer, NPotionHolder?>? FocusedPotionHolderRef =
        ReflectionCache.GetFieldRef<NPotionContainer, NPotionHolder?>("_focusedHolder");

    private NTopBar? _topBar;
    private IRunState? _runState;

    public string Key => "TopBar";

    public void Bind(NTopBar topBar, IRunState runState)
    {
        _topBar = topBar;
        _runState = runState;
    }

    public void Clear()
    {
        _topBar = null;
        _runState = null;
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

        NTopBar topBar = _topBar;
        IRunState runState = _runState;
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(topBar))
            {
                return;
            }

            topBar.Deck.Initialize(player);
            topBar.Gold.Initialize(player);
            topBar.Hp.Initialize(player);
            topBar.Portrait.Initialize(player);

            ResetPotionContainer(topBar.PotionContainer);
            topBar.PotionContainer.Initialize(runState);

            if (runState is RunState concreteRun && NRun.Instance?.GlobalUi?.RelicInventory is NRelicInventory relicInv && GodotObject.IsInstanceValid(relicInv))
            {
                ResetRelicInventory(relicInv);
                relicInv.Initialize(concreteRun);
            }
        }).CallDeferred();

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

    private static readonly AccessTools.FieldRef<NEndTurnButton, CardPile?>? EndTurnHandRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, CardPile?>("_playerHand");

    private static readonly AccessTools.FieldRef<NEndTurnButton, MegaLabel>? EndTurnLabelRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, MegaLabel>("_label");

    private static readonly AccessTools.FieldRef<NEndTurnButton, NMultiplayerVoteContainer>? EndTurnIconsRef =
        ReflectionCache.GetFieldRef<NEndTurnButton, NMultiplayerVoteContainer>("_playerIconContainer");

    private static readonly MethodInfo? EndTurnSetStateMethod =
        AccessTools.Method(typeof(NEndTurnButton), "SetState");

    private static readonly MethodInfo? EndTurnPulseMethod =
        ReflectionCache.GetMethod(typeof(NEndTurnButton), "StartOrStopPulseVfx", Type.EmptyTypes);

    private static readonly MethodInfo? PlayerActionsDisabledSetter =
        AccessTools.PropertySetter(typeof(CombatManager), "PlayerActionsDisabled");

    private NCombatUi? _combatUi;
    private NPlayerHand? _boundHand;

    public string Key => "CombatUi";
    public NPlayerHand? ActiveHand => _combatUi != null && GodotObject.IsInstanceValid(_combatUi) ? _combatUi.Hand : null;

    public void Bind(NCombatUi combatUi)
    {
        UnbindHand();
        _combatUi = combatUi;
        _boundHand = combatUi.Hand;
        if (_boundHand != null && GodotObject.IsInstanceValid(_boundHand))
        {
            _boundHand.ModeChanged += OnHandModeChanged;
        }

        SwitchGuard.RegisterLiveProbe(SwitchGuard.CardDrag, () =>
            _combatUi != null && GodotObject.IsInstanceValid(_combatUi) && _combatUi.Hand != null && _combatUi.Hand.InCardPlay);
        SwitchGuard.RegisterLiveProbe(SwitchGuard.CardSelectOpen, () =>
            _combatUi != null && GodotObject.IsInstanceValid(_combatUi) && _combatUi.Hand != null && _combatUi.Hand.IsInCardSelection);
    }

    public void Clear()
    {
        UnbindHand();
        _combatUi = null;
        SwitchGuard.ClearLiveProbes();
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
        if (hand == null || !hand.IsInCardSelection)
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.CardSelectOpen, false);
            SwitchGuard.ReevaluatePending();
            ControlAuthority.PopForeground();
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
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(ui))
            {
                return;
            }

            PilesRef?.Invoke(ui)?.Initialize(player);
            NStarCounter? starCounter = StarRef?.Invoke(ui);
            starCounter?.Initialize(player);
            RebindEndTurnButton(ui.EndTurnButton, state, player);

            if (EnergyRef != null && ui.EnergyCounterContainer != null)
            {
                NEnergyCounter? oldEnergy = EnergyRef(ui);
                if (starCounter != null && oldEnergy != null && GodotObject.IsInstanceValid(oldEnergy))
                {
                    starCounter.Reparent(ui.EnergyCounterContainer);
                    oldEnergy.QueueFree();
                }

                NEnergyCounter? nextEnergy = NEnergyCounter.Create(player);
                if (nextEnergy != null)
                {
                    EnergyRef(ui) = nextEnergy;
                    ui.EnergyCounterContainer.AddChild(nextEnergy);
                    starCounter?.Reparent(nextEnergy);
                }
            }

            RebuildHandForPlayer(ui.Hand, player);
        }).CallDeferred();

        return true;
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

        // Sync CombatManager.PlayerActionsDisabled to the newly active slot (not the previous slot).
        if (PlayerActionsDisabledSetter != null && isPlayerTurn)
        {
            bool shouldDisableActions = isReady || allReady || !player.Creature.IsAlive;
            PlayerActionsDisabledSetter.Invoke(CombatManager.Instance, new object[] { shouldDisableActions });
        }

        if (EndTurnHandRef != null)
        {
            EndTurnHandRef(btn) = PileType.Hand.GetPile(player);
        }

        EndTurnIconsRef?.Invoke(btn)?.RefreshPlayerVotes(animate: false);

        if (!isPlayerTurn)
        {
            return;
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
            ParameterInfo[] parameters = EndTurnSetStateMethod.GetParameters();
            if (parameters.Length == 1 && parameters[0].ParameterType.IsEnum)
            {
                bool canInteract = !allReady && player.Creature.IsAlive && (!isReady || CombatManager.Instance.CanUnEndTurn(player));
                // NEndTurnButton.State: Enabled = 0, Disabled = 1, Hidden = 2
                object stateValue = Enum.ToObject(parameters[0].ParameterType, canInteract ? 0 : 1);
                EndTurnSetStateMethod.Invoke(btn, new[] { stateValue });
            }
        }

        EndTurnPulseMethod?.Invoke(btn, null);
    }

    private static void RebuildHandForPlayer(NPlayerHand? hand, Player player)
    {
        if (hand == null || !GodotObject.IsInstanceValid(hand) || hand.CardHolderContainer == null)
        {
            return;
        }

        // Remove all existing holders from the previous player's hand cleanly.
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
                holder.Clear();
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
            NCard? cardNode = NCard.Create(cardModel);
            if (cardNode != null)
            {
                hand.Add(cardNode);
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
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"OnCombatEnded handler caught exception: {ex}");
        }
    }
}
