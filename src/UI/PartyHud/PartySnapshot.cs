using System;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.PartyHud;

internal enum TurnStatus
{
    Controlling,
    Pending,
    Ended,
    Dead,
}

internal readonly record struct CardBrief(
    string CardId,
    string Title,
    int Cost,
    string CostText,
    string Description,
    bool Playable,
    bool Upgraded,
    CardModel? ModelRef);

internal sealed class SlotSnapshot
{
    public const int MaxHandPreview = 12;

    public int Slot;
    public ulong NetId;
    public string CharacterId = string.Empty;
    public bool Alive;
    public bool IsCurrent;
    public int Hp;
    public int MaxHp;
    public int Block;
    public int Energy;
    public int MaxEnergy;
    public int Stars;
    public int HandCount;
    public int DrawCount;
    public int DiscardCount;
    public int ExhaustCount;
    public bool HasUsablePotion;
    public TurnStatus Status;
    public readonly CardBrief[] Hand = new CardBrief[MaxHandPreview];
    public int HandLength;
}

/// <summary>
/// Pooled 4-slot combat snapshot rebuilt on events or 0.1s throttle (zero per-frame GC allocation).
/// </summary>
internal sealed class PartySnapshot
{
    public readonly SlotSnapshot[] Slots =
    {
        new() { Slot = 1 },
        new() { Slot = 2 },
        new() { Slot = 3 },
        new() { Slot = 4 },
    };

    public int ActiveCount;

    /// <summary>
    /// 重建 4 槽位战斗快照；仅在需要展示卡牌明细时才清洗牌面描述以减少热路径开销。
    /// </summary>
    public void Rebuild(CombatState? combatState, bool includeCardDetails = false, bool includeHandCards = true, bool skipCurrentSlotHand = false)
    {
        int count = SoloSession.PlayerCount;
        if (count > SlotTheme.MaxSlots)
        {
            count = SlotTheme.MaxSlots;
        }

        ActiveCount = count;
        int currentSlot = ControlAuthority.CurrentSlot?.Index ?? 1;

        for (int i = 0; i < count; i++)
        {
            int slotIndex = i + 1;
            SlotSnapshot snap = Slots[i];
            SlotInfo? info = SoloSession.Slots.BySlot(slotIndex);
            snap.Slot = slotIndex;
            snap.NetId = info?.NetId ?? 0UL;
            snap.CharacterId = info?.CharacterId ?? string.Empty;
            snap.IsCurrent = slotIndex == currentSlot;
            snap.HandLength = 0;

            Player? player = combatState?.GetPlayer(snap.NetId);
            if (player == null)
            {
                snap.Alive = info?.IsAlive ?? false;
                snap.Status = snap.Alive ? (snap.IsCurrent ? TurnStatus.Controlling : TurnStatus.Pending) : TurnStatus.Dead;
                continue;
            }

            snap.Alive = player.Creature != null && player.Creature.IsAlive;
            snap.Hp = player.Creature?.CurrentHp ?? 0;
            snap.MaxHp = player.Creature?.MaxHp ?? 0;
            snap.Block = player.Creature?.Block ?? 0;

            PlayerCombatState? pcs = player.PlayerCombatState;
            if (pcs != null)
            {
                snap.Energy = pcs.Energy;
                snap.MaxEnergy = pcs.MaxEnergy;
                snap.Stars = pcs.Stars;
                snap.HandCount = pcs.Hand.Cards.Count;
                snap.DrawCount = pcs.DrawPile.Cards.Count;
                snap.DiscardCount = pcs.DiscardPile.Cards.Count;
                snap.ExhaustCount = pcs.ExhaustPile.Cards.Count;

                if (includeHandCards && (!skipCurrentSlotHand || !snap.IsCurrent))
                {
                    int copyLen = pcs.Hand.Cards.Count < SlotSnapshot.MaxHandPreview
                        ? pcs.Hand.Cards.Count
                        : SlotSnapshot.MaxHandPreview;
                    snap.HandLength = copyLen;
                    for (int c = 0; c < copyLen; c++)
                    {
                        CardModel card = pcs.Hand.Cards[c];
                        bool costsX = card.EnergyCost.CostsX;
                        int canonical = card.EnergyCost.Canonical;
                        int resolvedEnergy = costsX || canonical < 0
                            ? 0
                            : Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.All));

                        string costText = CardTextFormatter.FormatCostText(
                            costsX,
                            canonical,
                            resolvedEnergy,
                            card.HasStarCostX,
                            card.CurrentStarCost,
                            card.GetStarCostWithModifiers());

                        string description = includeCardDetails
                            ? ReadCleanDescription(card)
                            : string.Empty;

                        // CardModel.Title 自身已包含 +/+N 升级后缀，此处原样保留不再追加
                        snap.Hand[c] = new CardBrief(
                            card.Id.Entry,
                            card.Title ?? card.Id.Entry,
                            resolvedEnergy,
                            costText,
                            description,
                            card.CanPlay(),
                            card.IsUpgraded,
                            card);
                    }
                }
            }
            else
            {
                snap.Energy = 0;
                snap.MaxEnergy = 0;
                snap.Stars = 0;
                snap.HandCount = 0;
                snap.DrawCount = 0;
                snap.DiscardCount = 0;
                snap.ExhaustCount = 0;
            }

            snap.HasUsablePotion = false;
            foreach (PotionModel potion in player.Potions)
            {
                if (potion != null)
                {
                    snap.HasUsablePotion = true;
                    break;
                }
            }

            if (!snap.Alive)
            {
                snap.Status = TurnStatus.Dead;
            }
            else if (snap.IsCurrent)
            {
                snap.Status = TurnStatus.Controlling;
            }
            else if (TurnFlowController.HasEndedTurn(slotIndex))
            {
                snap.Status = TurnStatus.Ended;
            }
            else
            {
                snap.Status = TurnStatus.Pending;
            }
        }
    }

    public static string ReadCleanDescription(CardModel? card)
    {
        if (card == null)
        {
            return string.Empty;
        }

        try
        {
            return CardTextFormatter.StripBbCode(card.GetDescriptionForPile(PileType.Hand));
        }
        catch
        {
            return string.Empty;
        }
    }
}
