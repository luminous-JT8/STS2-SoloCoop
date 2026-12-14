using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.PartyHud;

/// <summary>
/// 挂载于原版 NMultiplayerPlayerState 下的轻量生命周期伴随节点：
/// 1. 统一维护所有本地角色在战斗中的能量/星数/手牌订阅与战后清理（消除因动态切换 LocalContext 导致的状态残留）；
/// 2. 随当前主控槽位更新原版名字牌高亮与右键打开原版详情面板。
/// </summary>
internal sealed class SoloNativePlayerStateTracker : Node
{
    private const string NodeTag = "SoloCoopNativePlayerStateTracker";

    private static readonly AccessTools.FieldRef<NMultiplayerPlayerState, MegaLabel?>? NameplateRef =
        ReflectionCache.GetFieldRef<NMultiplayerPlayerState, MegaLabel?>("_nameplateLabel");
    private static readonly AccessTools.FieldRef<NMultiplayerPlayerState, Control?>? EnergyContainerRef =
        ReflectionCache.GetFieldRef<NMultiplayerPlayerState, Control?>("_energyContainer");
    private static readonly AccessTools.FieldRef<NMultiplayerPlayerState, Control?>? StarContainerRef =
        ReflectionCache.GetFieldRef<NMultiplayerPlayerState, Control?>("_starContainer");
    private static readonly AccessTools.FieldRef<NMultiplayerPlayerState, Control?>? CardContainerRef =
        ReflectionCache.GetFieldRef<NMultiplayerPlayerState, Control?>("_cardContainer");
    private static readonly AccessTools.FieldRef<NMultiplayerPlayerState, TextureRect?>? TurnEndRef =
        ReflectionCache.GetFieldRef<NMultiplayerPlayerState, TextureRect?>("_turnEndIndicator");
    private static readonly MethodInfo? RefreshCombatValuesMethod =
        ReflectionCache.GetMethod(typeof(NMultiplayerPlayerState), "RefreshCombatValues", System.Type.EmptyTypes);

    private NMultiplayerPlayerState? _host;
    private PlayerCombatState? _boundCombatState;

    public static SoloNativePlayerStateTracker? Attach(NMultiplayerPlayerState host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is SoloNativePlayerStateTracker existing)
        {
            existing.RefreshControlVisual();
            return existing;
        }

        SoloNativePlayerStateTracker tracker = new() { Name = NodeTag, _host = host };
        host.AddChild(tracker);
        tracker.BindHostSignals();
        tracker.RefreshControlVisual();
        if (CombatManager.Instance.IsInProgress && host.Player?.PlayerCombatState != null)
        {
            tracker.BindCombatState();
        }
        return tracker;
    }

    private void BindHostSignals()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        if (_host?.Hitbox != null && GodotObject.IsInstanceValid(_host.Hitbox))
        {
            _host.Hitbox.GuiInput += OnHitboxGuiInput;
        }
    }

    public override void _ExitTree()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
        if (_host?.Hitbox != null && GodotObject.IsInstanceValid(_host.Hitbox))
        {
            _host.Hitbox.GuiInput -= OnHitboxGuiInput;
        }
        UnbindCombatState();
    }

    public void BindCombatState()
    {
        UnbindCombatState();
        Player? player = _host?.Player;
        PlayerCombatState? pcs = player?.PlayerCombatState;
        if (_host == null || !GodotObject.IsInstanceValid(_host) || player == null || pcs == null)
        {
            return;
        }

        _boundCombatState = pcs;
        if (EnergyContainerRef != null && EnergyContainerRef(_host) is Control ec) ec.Visible = true;
        if (StarContainerRef != null && StarContainerRef(_host) is Control sc) sc.Visible = player.Character is Regent || pcs.Stars > 0;
        if (CardContainerRef != null && CardContainerRef(_host) is Control cc) cc.Visible = true;

        pcs.EnergyChanged += OnEnergyOrStarsChanged;
        pcs.StarsChanged += OnEnergyOrStarsChanged;
        pcs.Hand.CardAdded += OnHandCardChanged;
        pcs.Hand.CardRemoved += OnHandCardChanged;
        InvokeRefreshCombatValues();
    }

    public void UnbindCombatState()
    {
        if (_boundCombatState != null)
        {
            _boundCombatState.EnergyChanged -= OnEnergyOrStarsChanged;
            _boundCombatState.StarsChanged -= OnEnergyOrStarsChanged;
            _boundCombatState.Hand.CardAdded -= OnHandCardChanged;
            _boundCombatState.Hand.CardRemoved -= OnHandCardChanged;
            _boundCombatState = null;
        }

        if (_host != null && GodotObject.IsInstanceValid(_host))
        {
            if (TurnEndRef != null && TurnEndRef(_host) is TextureRect te) te.Visible = false;
            if (EnergyContainerRef != null && EnergyContainerRef(_host) is Control ec) ec.Visible = false;
            if (StarContainerRef != null && StarContainerRef(_host) is Control sc) sc.Visible = false;
            if (CardContainerRef != null && CardContainerRef(_host) is Control cc) cc.Visible = false;
        }
    }

    private void OnEnergyOrStarsChanged(int _, int __) => InvokeRefreshCombatValues();
    private void OnHandCardChanged(CardModel _) => InvokeRefreshCombatValues();

    private void InvokeRefreshCombatValues()
    {
        if (_host != null && GodotObject.IsInstanceValid(_host) && _host.Player?.PlayerCombatState != null)
        {
            RefreshCombatValuesMethod?.Invoke(_host, null);
        }
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason) => RefreshControlVisual();

    public void RefreshControlVisual()
    {
        if (_host?.Player == null || !GodotObject.IsInstanceValid(_host) || NameplateRef == null)
        {
            return;
        }

        MegaLabel? label = NameplateRef(_host);
        SlotInfo? slot = SoloSession.Slots.ByNetId(_host.Player.NetId);
        if (label == null || !GodotObject.IsInstanceValid(label) || slot == null)
        {
            return;
        }

        bool isCurrent = ControlAuthority.CurrentSlot?.Index == slot.Index;
        string baseName = PlatformUtil.GetPlayerNameRaw(RunManager.Instance?.NetService?.Platform ?? PlatformType.None, _host.Player.NetId);
        label.SetTextAutoSize(isCurrent ? $"▶ {baseName}" : baseName);
        Color color = isCurrent ? SlotTheme.FocusGold.ToGodotColor() : StsColors.cream;
        label.AddThemeColorOverride("font_color", color);
    }

    private void OnHitboxGuiInput(InputEvent @event)
    {
        if (!SoloSession.IsActive || _host?.Player == null || @event is not InputEventMouseButton mb)
        {
            return;
        }

        if (mb.ButtonIndex == MouseButton.Right && !mb.Pressed && !NTargetManager.Instance.IsInSelection)
        {
            NCapstoneContainer.Instance?.Open(NMultiplayerPlayerExpandedState.Create(_host.Player));
            _host.GetViewport()?.SetInputAsHandled();
        }
    }
}
