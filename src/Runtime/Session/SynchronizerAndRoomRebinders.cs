using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;

namespace SoloCoop.Runtime.Session;

/// <summary>
/// Rebinds the cached _localPlayerId field across all 7 multiplayer synchronizers on RunManager
/// so Event/RestSite/Treasure/Reward/Flavor/OneOff commands always act for the currently controlled slot.
/// </summary>
internal sealed class RunSynchronizersRebindAdapter : IRebindAdapter
{
    private static readonly AccessTools.FieldRef<EventSynchronizer, ulong>? EventLocalId =
        ReflectionCache.GetFieldRef<EventSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<RestSiteSynchronizer, ulong>? RestSiteLocalId =
        ReflectionCache.GetFieldRef<RestSiteSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<TreasureRoomRelicSynchronizer, ulong>? TreasureLocalId =
        ReflectionCache.GetFieldRef<TreasureRoomRelicSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<RewardSynchronizer, ulong>? RewardLocalId =
        ReflectionCache.GetFieldRef<RewardSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<RewardsSetSynchronizer, ulong>? RewardsSetLocalId =
        ReflectionCache.GetFieldRef<RewardsSetSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<FlavorSynchronizer, ulong>? FlavorLocalId =
        ReflectionCache.GetFieldRef<FlavorSynchronizer, ulong>("_localPlayerId");

    private static readonly AccessTools.FieldRef<OneOffSynchronizer, ulong>? OneOffLocalId =
        ReflectionCache.GetFieldRef<OneOffSynchronizer, ulong>("_localPlayerId");

    public string Key => "RunSynchronizers";

    public bool TryRebind(ulong targetNetId)
    {
        RunManager? rm = RunManager.Instance;
        if (rm == null)
        {
            return false;
        }

        if (EventLocalId != null && rm.EventSynchronizer != null) EventLocalId(rm.EventSynchronizer) = targetNetId;
        if (RestSiteLocalId != null && rm.RestSiteSynchronizer != null) RestSiteLocalId(rm.RestSiteSynchronizer) = targetNetId;
        if (TreasureLocalId != null && rm.TreasureRoomRelicSynchronizer != null) TreasureLocalId(rm.TreasureRoomRelicSynchronizer) = targetNetId;
        if (RewardLocalId != null && rm.RewardSynchronizer != null) RewardLocalId(rm.RewardSynchronizer) = targetNetId;
        if (RewardsSetLocalId != null && rm.RewardsSetSynchronizer != null) RewardsSetLocalId(rm.RewardsSetSynchronizer) = targetNetId;
        if (FlavorLocalId != null && rm.FlavorSynchronizer != null) FlavorLocalId(rm.FlavorSynchronizer) = targetNetId;
        if (OneOffLocalId != null && rm.OneOffSynchronizer != null) OneOffLocalId(rm.OneOffSynchronizer) = targetNetId;

        return true;
    }
}

/// <summary>
/// Rebinds NEventRoom to the newly controlled slot's independent EventModel (e.g. Neow / Ancient / Personal events)
/// so each character's own options and proceed button are displayed and selectable on screen.
/// </summary>
internal sealed class EventRoomRebindAdapter : IRebindAdapter
{
    private static readonly AccessTools.FieldRef<NEventRoom, EventModel>? EventFieldRef =
        ReflectionCache.GetFieldRef<NEventRoom, EventModel>("_event");

    private static readonly MethodInfo? SetOptionsMethod =
        ReflectionCache.GetMethod(typeof(NEventRoom), "SetOptions", new[] { typeof(EventModel) });

    private static readonly MethodInfo? RefreshEventStateMethod =
        ReflectionCache.GetMethod(typeof(NEventRoom), "RefreshEventState", new[] { typeof(EventModel) });

    private static readonly MethodInfo? OnEnteringEventCombatMethod =
        ReflectionCache.GetMethod(typeof(NEventRoom), "OnEnteringEventCombat", Type.EmptyTypes);

    private NEventRoom? _eventRoom;
    private EventModel? _subscribedEvent;
    private Action<EventModel>? _refreshDelegate;
    private Action? _enteringCombatDelegate;

    public string Key => "EventRoom";

    public void Bind(NEventRoom room)
    {
        DetachEventHandlers();
        _eventRoom = room;
        _refreshDelegate = RefreshEventStateMethod != null
            ? (Action<EventModel>)Delegate.CreateDelegate(typeof(Action<EventModel>), room, RefreshEventStateMethod)
            : null;
        _enteringCombatDelegate = OnEnteringEventCombatMethod != null
            ? (Action)Delegate.CreateDelegate(typeof(Action), room, OnEnteringEventCombatMethod)
            : null;
        _subscribedEvent = EventFieldRef != null ? EventFieldRef(room) : null;
    }

    public void Clear()
    {
        DetachEventHandlers();
        _eventRoom = null;
        _refreshDelegate = null;
        _enteringCombatDelegate = null;
    }

    private void DetachEventHandlers()
    {
        if (_subscribedEvent != null)
        {
            if (_refreshDelegate != null)
            {
                _subscribedEvent.StateChanged -= _refreshDelegate;
            }
            if (_enteringCombatDelegate != null)
            {
                _subscribedEvent.EnteringEventCombat -= _enteringCombatDelegate;
            }
            _subscribedEvent = null;
        }
    }

    private void AttachEventHandlers(EventModel targetEvent)
    {
        if (_subscribedEvent == targetEvent)
        {
            return;
        }

        DetachEventHandlers();
        if (_refreshDelegate != null)
        {
            targetEvent.StateChanged += _refreshDelegate;
        }
        if (_enteringCombatDelegate != null)
        {
            targetEvent.EnteringEventCombat += _enteringCombatDelegate;
        }
        _subscribedEvent = targetEvent;
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_eventRoom == null || !GodotObject.IsInstanceValid(_eventRoom) || EventFieldRef == null)
        {
            return false;
        }

        EventSynchronizer? sync = RunManager.Instance?.EventSynchronizer;
        if (sync == null || sync.Events.Count == 0)
        {
            return false;
        }

        EventModel? targetEvent = null;
        foreach (EventModel ev in sync.Events)
        {
            if (ev.Owner != null && ev.Owner.NetId == targetNetId)
            {
                targetEvent = ev;
                break;
            }
        }

        if (targetEvent == null)
        {
            return false;
        }

        NEventRoom room = _eventRoom;
        EventModel prevEvent = EventFieldRef(room);
        if (ReferenceEquals(prevEvent, targetEvent))
        {
            AttachEventHandlers(targetEvent);
            return true;
        }

        // Detach NEventRoom's StateChanged/EnteringEventCombat from prevEvent and attach to targetEvent
        // so that when P2..Pn finish their independent event (e.g. Neow), RefreshEventState fires
        // and displays the "Proceed" ("继续") button!
        if (prevEvent != null)
        {
            if (_refreshDelegate != null) prevEvent.StateChanged -= _refreshDelegate;
            if (_enteringCombatDelegate != null) prevEvent.EnteringEventCombat -= _enteringCombatDelegate;
        }

        EventFieldRef(room) = targetEvent;
        AttachEventHandlers(targetEvent);

        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(room) || room.Layout == null)
            {
                return;
            }

            try
            {
                room.Layout.SetEvent(targetEvent);
                if (RefreshEventStateMethod != null)
                {
                    RefreshEventStateMethod.Invoke(room, new object[] { targetEvent });
                }
                else
                {
                    SetOptionsMethod?.Invoke(room, new object[] { targetEvent });
                }

                SoloLog.Trace($"EventRoom rebound to slot owner={targetNetId} finished={targetEvent.IsFinished}.");
            }
            catch (Exception ex)
            {
                SoloLog.Warn($"EventRoomRebindAdapter failed to refresh layout for {targetNetId}: {ex.Message}");
            }
        }).CallDeferred();

        return true;
    }
}

/// <summary>
/// Rebinds NRestSiteRoom option buttons whenever ControlAuthority switches slots at a Rest Site,
/// so each character sees their own Rest/Smith/Dig/Lift/Recall/Mend options.
/// </summary>
internal sealed class RestSiteRoomRebindAdapter : IRebindAdapter
{
    private static readonly MethodInfo? UpdateRestSiteOptionsMethod =
        ReflectionCache.GetMethod(typeof(NRestSiteRoom), "UpdateRestSiteOptions", Type.EmptyTypes);

    private NRestSiteRoom? _restSiteRoom;

    public string Key => "RestSiteRoom";

    public void Bind(NRestSiteRoom room)
    {
        _restSiteRoom = room;
    }

    public void Clear()
    {
        _restSiteRoom = null;
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_restSiteRoom == null || !GodotObject.IsInstanceValid(_restSiteRoom) || UpdateRestSiteOptionsMethod == null)
        {
            return false;
        }

        NRestSiteRoom room = _restSiteRoom;
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(room) || !room.IsInsideTree())
            {
                return;
            }

            try
            {
                UpdateRestSiteOptionsMethod.Invoke(room, null);
                SequenceToken token = SequenceCoordinator.ActiveToken;
                SlotInfo? slot = SoloSession.Slots.ByNetId(targetNetId);
                if (!token.IsValid || token.Kind != SequenceKind.RestSite || (slot != null && !SequenceCoordinator.IsDone(slot.Index)))
                {
                    room.EnableOptions();
                }

                SoloLog.Trace($"RestSiteRoom rebound to slot owner={targetNetId}.");
            }
            catch (Exception ex)
            {
                SoloLog.Warn($"RestSiteRoomRebindAdapter failed for {targetNetId}: {ex.Message}");
            }
        }).CallDeferred();

        return true;
    }
}

/// <summary>
/// Rebinds NMerchantInventory to the newly controlled slot's per-player MerchantInventory
/// so switching shoppers via ShopWalletTabs or hotkeys updates cards, relics, potions, and card removal cost.
/// </summary>
internal sealed class MerchantInventoryRebindAdapter : IRebindAdapter
{
    private static readonly AccessTools.FieldRef<NMerchantInventory, Control?>? CharCardContainerRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, Control?>("_characterCardContainer");

    private static readonly AccessTools.FieldRef<NMerchantInventory, Control?>? ColorlessCardContainerRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, Control?>("_colorlessCardContainer");

    private static readonly AccessTools.FieldRef<NMerchantInventory, Control?>? RelicContainerRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, Control?>("_relicContainer");

    private static readonly AccessTools.FieldRef<NMerchantInventory, Control?>? PotionContainerRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, Control?>("_potionContainer");

    private static readonly AccessTools.FieldRef<NMerchantInventory, Control?>? BlitzContainerRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, Control?>("_blitzContainer");

    private static readonly AccessTools.FieldRef<NMerchantInventory, NMerchantCardRemoval?>? CardRemovalRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, NMerchantCardRemoval?>("_cardRemovalNode");

    private static readonly AccessTools.FieldRef<NMerchantInventory, NMerchantDialogue>? DialogueRef =
        ReflectionCache.GetFieldRef<NMerchantInventory, NMerchantDialogue>("_merchantDialogue");

    private static readonly AccessTools.FieldRef<NMerchantCardRemoval, bool>? RemovalUnavailableRef =
        ReflectionCache.GetFieldRef<NMerchantCardRemoval, bool>("_isUnavailable");

    private static readonly AccessTools.FieldRef<NMerchantSlot, Control>? SlotHitboxRef =
        ReflectionCache.GetFieldRef<NMerchantSlot, Control>("_hitbox");

    private static readonly MethodInfo? InventorySetter =
        AccessTools.PropertySetter(typeof(NMerchantInventory), "Inventory");

    private static readonly MethodInfo? OnPurchaseCompletedMethod =
        ReflectionCache.GetMethod(typeof(NMerchantInventory), "OnPurchaseCompleted", new[] { typeof(PurchaseStatus), typeof(MerchantEntry) });

    private static readonly MethodInfo? SubscribeToEntriesMethod =
        ReflectionCache.GetMethod(typeof(NMerchantInventory), "SubscribeToEntries", Type.EmptyTypes);

    private static readonly MethodInfo? UpdateNavigationMethod =
        ReflectionCache.GetMethod(typeof(NMerchantInventory), "UpdateNavigation", Type.EmptyTypes);

    private static readonly MethodInfo? UpdateBlitzSelectionTextMethod =
        ReflectionCache.GetMethod(typeof(NMerchantInventory), "UpdateBlitzSelectionText", Type.EmptyTypes);

    private static readonly MethodInfo? SlotOnPurchaseFailedMethod =
        ReflectionCache.GetMethod(typeof(NMerchantSlot), "OnPurchaseFailed", new[] { typeof(PurchaseStatus) });

    private static readonly MethodInfo? CardUpdateVisualMethod =
        ReflectionCache.GetMethod(typeof(NMerchantCard), "UpdateVisual", Type.EmptyTypes);

    private static readonly MethodInfo? CardOnSuccessMethod =
        ReflectionCache.GetMethod(typeof(NMerchantCard), "OnSuccessfulPurchase", new[] { typeof(PurchaseStatus), typeof(MerchantEntry) });

    private static readonly MethodInfo? RelicUpdateVisualMethod =
        ReflectionCache.GetMethod(typeof(NMerchantRelic), "UpdateVisual", Type.EmptyTypes);

    private static readonly MethodInfo? RelicOnSuccessMethod =
        ReflectionCache.GetMethod(typeof(NMerchantRelic), "OnSuccessfulPurchase", new[] { typeof(PurchaseStatus), typeof(MerchantEntry) });

    private static readonly MethodInfo? PotionUpdateVisualMethod =
        ReflectionCache.GetMethod(typeof(NMerchantPotion), "UpdateVisual", Type.EmptyTypes);

    private static readonly MethodInfo? PotionOnSuccessMethod =
        ReflectionCache.GetMethod(typeof(NMerchantPotion), "OnSuccessfulPurchase", new[] { typeof(PurchaseStatus), typeof(MerchantEntry) });

    private static readonly MethodInfo? RemovalUpdateVisualMethod =
        ReflectionCache.GetMethod(typeof(NMerchantCardRemoval), "UpdateVisual", Type.EmptyTypes);

    private static readonly MethodInfo? RemovalOnSuccessMethod =
        ReflectionCache.GetMethod(typeof(NMerchantCardRemoval), "OnSuccessfulPurchase", new[] { typeof(PurchaseStatus), typeof(MerchantEntry) });

    private NMerchantInventory? _merchantInventory;

    public string Key => "MerchantInventory";

    public void Bind(NMerchantInventory inventory)
    {
        _merchantInventory = inventory;
    }

    public void Clear()
    {
        _merchantInventory = null;
    }

    public bool TryRebind(ulong targetNetId)
    {
        if (_merchantInventory == null || !GodotObject.IsInstanceValid(_merchantInventory) || InventorySetter == null)
        {
            return false;
        }

        RunManager? rm = RunManager.Instance;
        Player? player = rm?.DebugOnlyGetState()?.GetPlayer(targetNetId);
        if (player == null || rm?.MerchantSynchronizer == null)
        {
            return false;
        }

        MerchantInventory? nextInventory = rm.MerchantSynchronizer.GetInventoryFor(player);
        if (nextInventory == null)
        {
            return false;
        }

        NMerchantInventory ui = _merchantInventory;
        if (ReferenceEquals(ui.Inventory, nextInventory))
        {
            return true;
        }

        try
        {
            MerchantInventory? prev = ui.Inventory;
            NMerchantDialogue? dialogue = DialogueRef != null ? DialogueRef(ui) : null;
            Action<PurchaseStatus, MerchantEntry>? purchaseCompletedDelegate = OnPurchaseCompletedMethod != null
                ? (Action<PurchaseStatus, MerchantEntry>)Delegate.CreateDelegate(typeof(Action<PurchaseStatus, MerchantEntry>), ui, OnPurchaseCompletedMethod)
                : null;

            if (prev != null)
            {
                foreach (MerchantEntry entry in prev.AllEntries)
                {
                    if (purchaseCompletedDelegate != null)
                    {
                        entry.PurchaseCompleted -= purchaseCompletedDelegate;
                    }

                    if (dialogue != null)
                    {
                        entry.PurchaseFailed -= dialogue.ShowForPurchaseAttempt;
                    }
                }
            }

            InventorySetter.Invoke(ui, new object[] { nextInventory });

            Control? charCards = CharCardContainerRef?.Invoke(ui);
            if (charCards != null)
            {
                int count = Math.Min(nextInventory.CharacterCardEntries.Count, charCards.GetChildCount());
                for (int i = 0; i < count; i++)
                {
                    RebindCardSlot(charCards.GetChild<NMerchantCard>(i), nextInventory.CharacterCardEntries[i]);
                }
            }

            Control? colorlessCards = ColorlessCardContainerRef?.Invoke(ui);
            if (colorlessCards != null)
            {
                int count = Math.Min(nextInventory.ColorlessCardEntries.Count, colorlessCards.GetChildCount());
                for (int i = 0; i < count; i++)
                {
                    RebindCardSlot(colorlessCards.GetChild<NMerchantCard>(i), nextInventory.ColorlessCardEntries[i]);
                }
            }

            Control? relics = RelicContainerRef?.Invoke(ui);
            if (relics != null)
            {
                int count = Math.Min(nextInventory.RelicEntries.Count, relics.GetChildCount());
                for (int i = 0; i < count; i++)
                {
                    RebindRelicSlot(relics.GetChild<NMerchantRelic>(i), nextInventory.RelicEntries[i]);
                }
            }

            Control? potions = PotionContainerRef?.Invoke(ui);
            if (potions != null)
            {
                int count = Math.Min(nextInventory.PotionEntries.Count, potions.GetChildCount());
                for (int i = 0; i < count; i++)
                {
                    RebindPotionSlot(potions.GetChild<NMerchantPotion>(i), nextInventory.PotionEntries[i]);
                }
            }

            NMerchantCardRemoval? removal = CardRemovalRef?.Invoke(ui);
            if (removal != null && nextInventory.CardRemovalEntry != null)
            {
                RebindRemovalSlot(removal, nextInventory.CardRemovalEntry);
            }

            Control? blitz = BlitzContainerRef?.Invoke(ui);
            if (blitz != null)
            {
                int count = Math.Min(nextInventory.BlitzEntries.Count, blitz.GetChildCount());
                for (int i = 0; i < count; i++)
                {
                    NBlitzMerchantSlot slot = blitz.GetChild<NBlitzMerchantSlot>(i);
                    BlitzMerchantEntry nextEntry = nextInventory.BlitzEntries[i];
                    RestoreSlotInteractivity(slot, nextEntry.IsStocked);
                    slot.FillSlot(nextEntry);
                }
            }

            UpdateBlitzSelectionTextMethod?.Invoke(ui, null);
            SubscribeToEntriesMethod?.Invoke(ui, null);
            UpdateNavigationMethod?.Invoke(ui, null);
            SoloLog.Trace($"MerchantInventory rebound to slot owner={targetNetId}.");
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"MerchantInventoryRebindAdapter failed for {targetNetId}: {ex.Message}");
        }

        return true;
    }

    private static void DetachEntryEvents(
        NMerchantSlot slot,
        MerchantEntry? oldEntry,
        MethodInfo? updateVisualMethod,
        MethodInfo? onSuccessMethod)
    {
        if (oldEntry == null)
        {
            return;
        }

        if (updateVisualMethod != null)
        {
            Action updateDel = (Action)Delegate.CreateDelegate(typeof(Action), slot, updateVisualMethod);
            oldEntry.EntryUpdated -= updateDel;
        }

        if (SlotOnPurchaseFailedMethod != null)
        {
            Action<PurchaseStatus> failDel = (Action<PurchaseStatus>)Delegate.CreateDelegate(typeof(Action<PurchaseStatus>), slot, SlotOnPurchaseFailedMethod);
            oldEntry.PurchaseFailed -= failDel;
        }

        if (onSuccessMethod != null)
        {
            Action<PurchaseStatus, MerchantEntry> okDel = (Action<PurchaseStatus, MerchantEntry>)Delegate.CreateDelegate(typeof(Action<PurchaseStatus, MerchantEntry>), slot, onSuccessMethod);
            oldEntry.PurchaseCompleted -= okDel;
        }
    }

    private static void RestoreSlotInteractivity(NMerchantSlot slot, bool isStocked)
    {
        slot.Visible = isStocked;
        slot.MouseFilter = isStocked ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        slot.FocusMode = isStocked ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
    }

    private static void RebindCardSlot(NMerchantCard slot, MerchantCardEntry nextEntry)
    {
        if (ReferenceEquals(slot.Entry, nextEntry))
        {
            return;
        }

        DetachEntryEvents(slot, slot.Entry, CardUpdateVisualMethod, CardOnSuccessMethod);
        RestoreSlotInteractivity(slot, nextEntry.CreationResult != null);
        slot.FillSlot(nextEntry);
    }

    private static void RebindRelicSlot(NMerchantRelic slot, MerchantRelicEntry nextEntry)
    {
        if (ReferenceEquals(slot.Entry, nextEntry))
        {
            return;
        }

        DetachEntryEvents(slot, slot.Entry, RelicUpdateVisualMethod, RelicOnSuccessMethod);
        RestoreSlotInteractivity(slot, nextEntry.Model != null);
        slot.FillSlot(nextEntry);
    }

    private static void RebindPotionSlot(NMerchantPotion slot, MerchantPotionEntry nextEntry)
    {
        if (ReferenceEquals(slot.Entry, nextEntry))
        {
            return;
        }

        DetachEntryEvents(slot, slot.Entry, PotionUpdateVisualMethod, PotionOnSuccessMethod);
        RestoreSlotInteractivity(slot, nextEntry.Model != null);
        slot.FillSlot(nextEntry);
    }

    private static void RebindRemovalSlot(NMerchantCardRemoval slot, MerchantCardRemovalEntry nextEntry)
    {
        if (ReferenceEquals(slot.Entry, nextEntry))
        {
            return;
        }

        DetachEntryEvents(slot, slot.Entry, RemovalUpdateVisualMethod, RemovalOnSuccessMethod);
        if (!nextEntry.Used)
        {
            if (RemovalUnavailableRef != null)
            {
                RemovalUnavailableRef(slot) = false;
            }

            Control? hitbox = SlotHitboxRef?.Invoke(slot);
            if (hitbox != null && GodotObject.IsInstanceValid(hitbox))
            {
                hitbox.MouseFilter = Control.MouseFilterEnum.Stop;
            }

            slot.Visible = true;
            slot.MouseFilter = Control.MouseFilterEnum.Stop;
            slot.FocusMode = Control.FocusModeEnum.All;
        }

        slot.FillSlot(nextEntry);
    }
}
