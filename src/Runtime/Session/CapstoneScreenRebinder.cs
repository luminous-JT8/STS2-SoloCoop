using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;

namespace SoloCoop.Runtime.Session;

/// <summary>
/// 当右上角卡组查看界面（NDeckViewScreen）或战斗牌堆查看界面（NCardPileScreen）处于打开状态时，
/// 切换控制角色原地同步刷新展示新角色的卡组/牌堆与职业配色，保留当前排序与查看升级状态。
/// </summary>
internal static class CapstoneScreenRebinder
{
    private static readonly AccessTools.FieldRef<NDeckViewScreen, Player?>? DeckPlayerRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, Player?>("_player");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, CardPile?>? DeckPileRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, CardPile?>("_pile");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, Control?>? DeckBgRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, Control?>("_bg");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, NCardViewSortButton?>? ObtainedSorterRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, NCardViewSortButton?>("_obtainedSorter");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, NCardViewSortButton?>? TypeSorterRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, NCardViewSortButton?>("_typeSorter");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, NCardViewSortButton?>? CostSorterRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, NCardViewSortButton?>("_costSorter");
    private static readonly AccessTools.FieldRef<NDeckViewScreen, NCardViewSortButton?>? AlphabetSorterRef =
        Core.ReflectionCache.GetFieldRef<NDeckViewScreen, NCardViewSortButton?>("_alphabetSorter");
    private static readonly FieldInfo? InspectCardScreenField =
        AccessTools.Field(typeof(NCardsViewScreen), "_inspectCardScreen");
    private static readonly MethodInfo? DeckOnPileChangedMethod =
        Core.ReflectionCache.GetMethod(typeof(NDeckViewScreen), "OnPileContentsChanged", Type.EmptyTypes);

    private static readonly MethodInfo? PilePropSetter =
        AccessTools.PropertySetter(typeof(NCardPileScreen), "Pile");
    private static readonly MethodInfo? CardPileOnChangedMethod =
        Core.ReflectionCache.GetMethod(typeof(NCardPileScreen), "OnPileContentsChanged", Type.EmptyTypes);

    public static void SyncWithPlayer(NTopBar topBar, Player nextPlayer)
    {
        ICapstoneScreen? capstone = NCapstoneContainer.Instance?.CurrentCapstoneScreen;
        if (capstone == null)
        {
            return;
        }

        if (capstone is NDeckViewScreen deckScreen && GodotObject.IsInstanceValid(deckScreen))
        {
            SyncDeckView(topBar, deckScreen, nextPlayer);
        }
        else if (capstone is NCardPileScreen pileScreen && GodotObject.IsInstanceValid(pileScreen))
        {
            SyncCardPileView(pileScreen, nextPlayer);
        }
    }

    private static void SyncDeckView(NTopBar topBar, NDeckViewScreen screen, Player nextPlayer)
    {
        if (DeckPlayerRef == null || DeckPileRef == null || DeckOnPileChangedMethod == null)
        {
            return;
        }

        Player? prevPlayer = DeckPlayerRef(screen);
        if (ReferenceEquals(prevPlayer, nextPlayer))
        {
            return;
        }

        if (InspectCardScreenField?.GetValue(screen) is Control { Visible: true } inspectModal)
        {
            inspectModal.Visible = false;
        }

        Action onPileChanged = (Action)Delegate.CreateDelegate(typeof(Action), screen, DeckOnPileChangedMethod);
        CardPile? oldPile = DeckPileRef(screen);
        if (oldPile != null)
        {
            oldPile.ContentsChanged -= onPileChanged;
        }

        CardPile nextPile = PileType.Deck.GetPile(nextPlayer);
        DeckPlayerRef(screen) = nextPlayer;
        DeckPileRef(screen) = nextPile;
        nextPile.ContentsChanged += onPileChanged;

        if (nextPlayer.Character?.CardPool?.FrameMaterial is ShaderMaterial mat)
        {
            if (DeckBgRef?.Invoke(screen) is Control bg) bg.Material = mat;
            ObtainedSorterRef?.Invoke(screen)?.SetHue(mat);
            TypeSorterRef?.Invoke(screen)?.SetHue(mat);
            CostSorterRef?.Invoke(screen)?.SetHue(mat);
            AlphabetSorterRef?.Invoke(screen)?.SetHue(mat);
        }

        DeckOnPileChangedMethod.Invoke(screen, null);
        topBar.Deck?.ToggleAnimState();
    }

    private static void SyncCardPileView(NCardPileScreen screen, Player nextPlayer)
    {
        if (nextPlayer.PlayerCombatState == null || PilePropSetter == null || CardPileOnChangedMethod == null)
        {
            return;
        }

        CardPile? oldPile = screen.Pile;
        if (oldPile == null)
        {
            return;
        }

        CardPile nextPile = oldPile.Type.GetPile(nextPlayer);
        if (ReferenceEquals(oldPile, nextPile))
        {
            return;
        }

        Action onPileChanged = (Action)Delegate.CreateDelegate(typeof(Action), screen, CardPileOnChangedMethod);
        oldPile.ContentsChanged -= onPileChanged;
        PilePropSetter.Invoke(screen, new object[] { nextPile });
        nextPile.ContentsChanged += onPileChanged;
        CardPileOnChangedMethod.Invoke(screen, null);
    }
}
