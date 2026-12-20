using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Jarvis.Core;

namespace Jarvis.Audio;

/// <summary>One of Claude's audio sessions, as Windows reports it now.</summary>
/// <param name="Owner">The process it works for: the Claude Code that started a call helper, otherwise itself.</param>
public readonly record struct SessionInfo(
    ClaudeProgram Program, bool IsMic, string Device, uint ProcessId, uint Owner, bool IsActive, float Peak, float DevicePeak);

/// <summary>
/// Finds Claude's audio sessions and reads their level meters. It never opens an
/// audio stream, so nothing is recorded. Use from one thread.
/// </summary>
public sealed class ClaudeSessions : IDisposable
{
    private sealed record Found(
        ClaudeProgram Program, bool IsMic, string Device, uint ProcessId, uint Owner, AudioSessionControl Session, AudioMeterInformation DeviceMeter)
    {
        /// <summary>Whether it was last muted or unmuted here; null before either.</summary>
        public bool? IsMuted { get; set; }
    }

    /// <summary>
    /// Keeps calls from hearing the microphone, which other programs still do. Windows
    /// remembers this for a program's next run, so it is always undone. Null only looks, and
    /// leaves them as they are.
    /// </summary>
    public bool? IsMuted { get; set; }

    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly List<MMDevice> _devices = [];
    private readonly List<Found> _sessions = [];

    /// <summary>
    /// Looks for sessions again. Windows does not add new ones to an old list.
    /// Looking at microphones alone is cheaper and enough to notice that something started.
    /// </summary>
    public void Refresh(bool micsOnly = false)
    {
        Release();
        AddDevices(DataFlow.Capture);
        if (!micsOnly) AddDevices(DataFlow.Render);
    }

    private void AddDevices(DataFlow flow)
    {
        using var endpoints = _enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active);
        for (int i = 0; i < endpoints.Count; i++)
        {
            MMDevice device = endpoints[i];
            _devices.Add(device);
            try { AddClaudeSessions(device, flow == DataFlow.Capture); }
            catch (COMException) { /* The device was unplugged while we looked at it. */ }
        }
    }

    private void AddClaudeSessions(MMDevice device, bool isMic)
    {
        var sessions = device.AudioSessionManager.Sessions;
        for (int i = 0; i < sessions.Count; i++)
        {
            AudioSessionControl session = sessions[i];
            uint processId = session.GetProcessID;
            ProcessInfo? process = ProcessInfo.Of(processId);
            ClaudeProgram program = ClaudePrograms.Identify(process?.Path, process?.CommandLine);
            if (program == ClaudeProgram.None)
            {
                session.Dispose();
                continue;
            }
            uint owner = program == ClaudeProgram.TerminalCall ? process!.Value.Parent : processId;
            _sessions.Add(new Found(program, isMic, device.FriendlyName, processId, owner, session, device.AudioMeterInformation));
        }
    }

    public IReadOnlyList<SessionInfo> Read()
    {
        var result = new List<SessionInfo>(_sessions.Count);
        foreach (Found found in _sessions)
        {
            try
            {
                AudioSessionState state = found.Session.State;
                bool isActive = state == AudioSessionState.AudioSessionStateActive;
                if (found.IsMic && IsMuted is { } isMuted)
                {
                    if (IsOpenCall(found)) SetMuted(found, isMuted);
                    // Windows keeps one mute for all of a program's sessions on a microphone. Undoing it for
                    // dictation, or for a call that ended, would let the open call hear you again.
                    else if (!isMuted || !_sessions.Any(other => other.Device == found.Device && IsOpenCall(other))) SetMuted(found, false);
                }
                // The microphone's own meter goes on for other programs, so it is not asked while muted.
                bool isHeard = isActive && found.IsMuted != true;
                result.Add(new SessionInfo(found.Program, found.IsMic, found.Device, found.ProcessId, found.Owner, isActive,
                    isHeard ? found.Session.AudioMeterInformation.MasterPeakValue : 0,
                    isHeard ? found.DeviceMeter.MasterPeakValue : 0));
            }
            catch (COMException) { /* The session or device went away; the next refresh drops it. */ }
        }
        return result;
    }

    /// <summary>Folds the sessions into one reading.</summary>
    public static AudioReading Summarize(double seconds, IReadOnlyList<SessionInfo> sessions)
    {
        bool mic = false, speaker = false;
        float micPeak = 0, claudePeak = 0, dictationPeak = 0;
        uint dictating = 0, calling = 0;
        foreach (SessionInfo session in sessions)
        {
            if (!session.IsActive) continue;
            float heard = Math.Max(session.Peak, session.DevicePeak);
            if (session.Program == ClaudeProgram.TerminalCall) calling = session.Owner;
            switch (session.Program, session.IsMic)
            {
                case (ClaudeProgram.Desktop or ClaudeProgram.TerminalCall, true):
                    (mic, micPeak) = (true, Math.Max(micPeak, heard));
                    break;
                case (ClaudeProgram.Desktop or ClaudeProgram.TerminalCall, false):
                    (speaker, claudePeak) = (true, Math.Max(claudePeak, session.Peak));
                    break;
                case (ClaudeProgram.Terminal, true):
                    (dictating, dictationPeak) = (session.Owner, Math.Max(dictationPeak, heard));
                    break;
            }
        }
        return new AudioReading(seconds, mic, speaker, micPeak, claudePeak, dictating, dictationPeak, calling);
    }

    private static bool IsOpenCall(Found found) =>
        found.IsMic && found.Program != ClaudeProgram.Terminal && found.Session.State != AudioSessionState.AudioSessionStateExpired;

    private static void SetMuted(Found found, bool isMuted)
    {
        if (found.IsMuted == isMuted) return;
        // The first look also clears a mute left behind by a Jarvis that was stopped by force.
        if (found.Session.SimpleAudioVolume.Mute != isMuted) found.Session.SimpleAudioVolume.Mute = isMuted;
        found.IsMuted = isMuted;
    }

    private void Release()
    {
        foreach (Found found in _sessions) found.Session.Dispose();
        foreach (MMDevice device in _devices) device.Dispose();
        _sessions.Clear();
        _devices.Clear();
    }

    public void Dispose()
    {
        foreach (Found found in _sessions.Where(f => f.IsMuted == true))
        {
            try { SetMuted(found, false); }
            catch (COMException) { /* The device is gone, and its sessions with it. */ }
        }
        Release();
        _enumerator.Dispose();
    }
}
