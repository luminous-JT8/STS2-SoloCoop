using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Net;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Save;

/// <summary>
/// Dedicated SoloCoop Quick Save-Load (Quick SL) controller bound to F6.
/// Reloads the current SoloCoop multiplayer run save directly via a headless LoadRunLobby
/// without returning to the main menu, resetting the current floor/combat cleanly.
/// </summary>
internal static class QuickSaveLoadController
{
    private static bool _isReloading;

    public static bool IsReloading => _isReloading;

    public static bool TriggerQuickSl()
    {
        if (_isReloading || !SoloSession.IsActive || RunManager.Instance == null || !RunManager.Instance.IsInProgress)
        {
            return false;
        }

        _ = TaskHelper.RunSafely(QuickSlAsync());
        return true;
    }

    private static async Task QuickSlAsync()
    {
        if (_isReloading)
        {
            return;
        }

        _isReloading = true;
        LoadRunLobby? lobby = null;

        try
        {
            ulong hostNetId = SoloSession.HostNetId;
            SoloMode mode = SoloSession.Mode;

            // Wait for any in-flight save write to finish before reading.
            Task? pendingSave = SaveManager.Instance?.CurrentRunSaveTask;
            if (pendingSave != null)
            {
                await pendingSave;
            }

            if (SaveManager.Instance == null || NGame.Instance == null || RunManager.Instance == null)
            {
                return;
            }

            ReadSaveResult<SerializableRun> readResult =
                SaveManager.Instance.LoadAndCanonicalizeMultiplayerRunSave(hostNetId);

            if (!readResult.Success || readResult.SaveData == null)
            {
                SoloLog.Warn($"Quick SL aborted: multiplayer save load failed (status={readResult.Status}).");
                ShowToast("SoloCoop: 未找到可读取的多人存档");
                return;
            }

            SerializableRun savedRun = readResult.SaveData;
            List<ulong> slots = new(savedRun.Players.Count);
            foreach (SerializablePlayer p in savedRun.Players)
            {
                slots.Add(p.NetId);
            }

            if (slots.Count < 2)
            {
                SoloLog.Warn($"Quick SL aborted: save has only {slots.Count} player(s).");
                ShowToast("SoloCoop: 存档角色数不足，无法快速读档");
                return;
            }

            SoloLog.Event("quick-sl", $"startTime={savedRun.StartTime} slots={slots.Count} mode={mode}");
            ShowToast("SoloCoop: 快速读档中...");

            await NGame.Instance.Transition.FadeOut(0.15f);

            // Clear any pending switch guards and reward serialization gates before tearing down the current run.
            SwitchGuard.ClearAll();
            Patches.Rewards.RewardsSet_Offer_Patch.ResetGate();

            // Clean up current run (also cleanly resets SoloSession via RunManager_CleanUp_Patch).
            RunManager.Instance.CleanUp();

            // Re-bootstrap SoloSession + LoopbackNetService + headless LoadRunLobby.
            SoloSession.BeginFromSave(slots, mode);
            LocalContext.NetId = slots[0];
            LoopbackNetService net = new(slots[0]);
            SoloSession.AttachNetService(net);

            lobby = new LoadRunLobby(net, new HeadlessLoadRunLobbyListener(), savedRun);
            lobby.AddLocalHostPlayer();

            for (int i = 1; i < slots.Count; i++)
            {
                ulong peerId = slots[i];
                net.AddPseudoPeer(peerId);
                net.DispatchAs(new ClientLoadJoinRequestMessage(), peerId);
            }

            net.SetSender(slots[0]);

            RunState runState = RunState.FromSerializable(savedRun);
            await RunManager.Instance.SetUpSavedMultiplayer(runState, lobby);
            // 在 LoadRun 进入房间前即关闭冗余跨网同步/校验/回放，避免读档进房早期产生额外大包序列化与 GC 停顿
            GameSessionBridge.ConfigureLocalLoopbackPerformance();
            await NGame.Instance.LoadRun(runState, savedRun.PreFinishedRoom);

            lobby.CleanUp(disconnectSession: false);
            lobby = null;

            await NGame.Instance.Transition.FadeIn(0.15f);
            ShowToast("SoloCoop: 快速读档完成");
        }
        catch (Exception ex)
        {
            SoloLog.Error($"Quick SL failed: {ex}");
            try
            {
                lobby?.CleanUp(disconnectSession: true, NetError.InternalError);
                if (NGame.Instance != null)
                {
                    await NGame.Instance.ReturnToMainMenuWithInternalError(ex);
                }
            }
            catch (Exception cleanupEx)
            {
                SoloLog.Error($"Quick SL recovery cleanup failed: {cleanupEx}");
            }
        }
        finally
        {
            _isReloading = false;
        }
    }

    private static void ShowToast(string text)
    {
        try
        {
            if (NGame.Instance != null)
            {
                NFullscreenTextVfx? vfx = NFullscreenTextVfx.Create(text);
                if (vfx != null)
                {
                    NGame.Instance.AddChildSafely(vfx);
                }
            }
        }
        catch
        {
            // Non-fatal UI toast failure.
        }
    }

    private sealed class HeadlessLoadRunLobbyListener : ILoadRunLobbyListener
    {
        public void PlayerConnected(LoadRunLobbyPlayer player) { }
        public void RemotePlayerDisconnected(ulong playerId) { }
        public Task<bool> ShouldAllowRunToBegin() => Task.FromResult(true);
        public void BeginRun() { }
        public void PlayerReadyChanged(ulong playerId) { }
        public void LocalPlayerDisconnected(NetErrorInfo info) { }
    }
}
