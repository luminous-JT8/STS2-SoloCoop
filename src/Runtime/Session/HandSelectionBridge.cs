using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using SoloCoop.Core;
using SoloCoop.UI;

namespace SoloCoop.Runtime.Session;

/// <summary>
/// 手牌选牌跨视角暂存与恢复桥：
/// 当某角色触发手牌选牌（烘焙手套、赌徒筹码、放电异虾注能选牌卡等）时，允许玩家切到队友视角查看手牌/牌堆/遗物/药水，
/// 切离期间挂起选牌遮罩与控件并保持原 TaskCompletionSource 不中断，切回选牌拥有者时无损恢复选牌界面。
/// </summary>
internal static class HandSelectionBridge
{
    private static readonly AccessTools.FieldRef<NPlayerHand, NPlayerHand.Mode>? CurrentModeRef =
        ReflectionCache.GetFieldRef<NPlayerHand, NPlayerHand.Mode>("_currentMode");

    private static readonly AccessTools.FieldRef<NPlayerHand, TaskCompletionSource<IEnumerable<CardModel>>?>? SelectionTcsRef =
        ReflectionCache.GetFieldRef<NPlayerHand, TaskCompletionSource<IEnumerable<CardModel>>?>("_selectionCompletionSource");

    private static readonly AccessTools.FieldRef<NPlayerHand, List<CardModel>>? SelectedCardsRef =
        ReflectionCache.GetFieldRef<NPlayerHand, List<CardModel>>("_selectedCards");

    private static readonly AccessTools.FieldRef<NPlayerHand, Control?>? BackstopRef =
        ReflectionCache.GetFieldRef<NPlayerHand, Control?>("_selectModeBackstop");

    private static readonly AccessTools.FieldRef<NPlayerHand, Control?>? SelectedContainerRef =
        ReflectionCache.GetFieldRef<NPlayerHand, Control?>("_selectedHandCardContainer");

    private static readonly AccessTools.FieldRef<NPlayerHand, Control?>? UpgradeContainerRef =
        ReflectionCache.GetFieldRef<NPlayerHand, Control?>("_upgradePreviewContainer");

    private static readonly AccessTools.FieldRef<NPlayerHand, NConfirmButton?>? ConfirmButtonRef =
        ReflectionCache.GetFieldRef<NPlayerHand, NConfirmButton?>("_selectModeConfirmButton");

    private static readonly AccessTools.FieldRef<NPlayerHand, MegaRichTextLabel?>? HeaderRef =
        ReflectionCache.GetFieldRef<NPlayerHand, MegaRichTextLabel?>("_selectionHeader");

    private static readonly MethodInfo? UpdateVisibilityMethod =
        ReflectionCache.GetMethod(typeof(NPlayerHand), "UpdateSelectModeCardVisibility", Type.EmptyTypes);

    private static readonly MethodInfo? RefreshConfirmMethod =
        ReflectionCache.GetMethod(typeof(NPlayerHand), "RefreshSelectModeConfirmButton", Type.EmptyTypes);

    private static ulong _ownerNetId;
    private static NPlayerHand.Mode _savedMode = NPlayerHand.Mode.SimpleSelect;
    private static string _originalHeaderText = string.Empty;
    private static bool _isSuspended;

    public static ulong OwnerNetId => _ownerNetId;
    public static bool IsSuspended => _isSuspended;

    public static void BeginSelection(ulong ownerNetId, NPlayerHand.Mode mode, CardSelectorPrefs prefs)
    {
        _ownerNetId = ownerNetId;
        _savedMode = mode is NPlayerHand.Mode.SimpleSelect or NPlayerHand.Mode.UpgradeSelect
            ? mode
            : NPlayerHand.Mode.SimpleSelect;
        _isSuspended = false;
        try
        {
            _originalHeaderText = "[center]" + prefs.Prompt.GetFormattedText() + "[/center]";
        }
        catch
        {
            _originalHeaderText = string.Empty;
        }
    }

    public static void Reset()
    {
        _ownerNetId = 0UL;
        _isSuspended = false;
        _originalHeaderText = string.Empty;
    }

    public static bool HasPendingSelection(NPlayerHand? hand)
    {
        if (hand == null || !GodotObject.IsInstanceValid(hand))
        {
            return false;
        }

        if (_ownerNetId != 0UL && SelectionTcsRef != null)
        {
            TaskCompletionSource<IEnumerable<CardModel>>? tcs = SelectionTcsRef(hand);
            if (tcs?.Task is { IsCompleted: false })
            {
                return true;
            }

            // 选牌任务已结束，自动清理挂起上下文
            Reset();
        }

        return hand.IsInCardSelection;
    }

    public static bool IsCardHeldInSelection(NPlayerHand hand, ulong playerNetId, CardModel card)
    {
        if (!HasPendingSelection(hand) || _ownerNetId != playerNetId || SelectedCardsRef == null)
        {
            return false;
        }

        List<CardModel>? selected = SelectedCardsRef(hand);
        return selected != null && selected.Contains(card);
    }

    public static void PrepareBeforeRebuild(NPlayerHand hand)
    {
        if (CurrentModeRef != null && HasPendingSelection(hand))
        {
            // 暂置为 Mode.None（不触发 ModeChanged 信号），防止 Rebuild 期间 Add 卡牌误跑选牌过滤器
            CurrentModeRef(hand) = NPlayerHand.Mode.None;
        }
    }

    public static void ApplyAfterRebuild(NPlayerHand hand, ulong targetNetId)
    {
        if (CurrentModeRef == null)
        {
            return;
        }

        if (!HasPendingSelection(hand) || _ownerNetId == 0UL)
        {
            if (CurrentModeRef(hand) == NPlayerHand.Mode.None)
            {
                CurrentModeRef(hand) = NPlayerHand.Mode.Play;
            }
            return;
        }

        Control? backstop = BackstopRef?.Invoke(hand);
        Control? selectedContainer = SelectedContainerRef?.Invoke(hand);
        Control? upgradeContainer = UpgradeContainerRef?.Invoke(hand);
        NConfirmButton? confirmBtn = ConfirmButtonRef?.Invoke(hand);
        MegaRichTextLabel? header = HeaderRef?.Invoke(hand);

        if (targetNetId != _ownerNetId)
        {
            _isSuspended = true;
            CurrentModeRef(hand) = NPlayerHand.Mode.None;
            if (backstop != null) { backstop.Visible = false; backstop.MouseFilter = Control.MouseFilterEnum.Ignore; }
            if (selectedContainer != null) selectedContainer.Visible = false;
            if (upgradeContainer != null) upgradeContainer.Visible = false;
            confirmBtn?.Disable();
            if (hand.PeekButton != null) hand.PeekButton.Visible = false;
            if (header != null)
            {
                SlotInfo? ownerSlot = SoloSession.Slots.ByNetId(_ownerNetId);
                string badge = ownerSlot != null ? SlotTheme.GetBadge(ownerSlot.Index) : "?";
                header.Visible = true;
                header.Text = $"[center]观察视角 — 切回 [{badge}] 继续完成选牌[/center]";
            }
            return;
        }

        _isSuspended = false;
        CurrentModeRef(hand) = _savedMode;
        if (backstop != null) { backstop.Visible = true; backstop.MouseFilter = Control.MouseFilterEnum.Stop; backstop.SelfModulate = Colors.White; }
        if (selectedContainer != null) selectedContainer.Visible = true;
        if (upgradeContainer != null) upgradeContainer.Visible = _savedMode == NPlayerHand.Mode.UpgradeSelect && (SelectedCardsRef?.Invoke(hand)?.Count ?? 0) > 0;
        if (hand.PeekButton != null) hand.PeekButton.Visible = true;
        if (header != null) { header.Visible = true; if (!string.IsNullOrEmpty(_originalHeaderText)) header.Text = _originalHeaderText; }
        if (hand.CardHolderContainer != null)
        {
            foreach (Node child in hand.CardHolderContainer.GetChildren())
            {
                if (child is NHandCardHolder holder) holder.InSelectMode = true;
            }
        }
        UpdateVisibilityMethod?.Invoke(hand, null);
        RefreshConfirmMethod?.Invoke(hand, null);
    }
}
