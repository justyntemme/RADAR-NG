using System;
using RDA.Integration;
using UnityEngine;

// Compile into an OPTIONAL adapter assembly, loaded by its host only after RADAR
// discovery/version checks. Do not put RDA-typed fields in the host's core plugin.
public sealed class RadarAdapterExample : MonoBehaviour
{
    private IRadarSession? _session;
    private IRadarPresentation? _presentation;
    private IRadarDisplayLease? _display;
    private IDisposable? _subscription;
    private bool _refreshLegends, _disconnected;
    private string? _pressedFunction;
    private long _pressedRevision;
    public Action<RadarPageSnapshot>? DrawInformationalLegends;

    public bool Attach(RectTransform dedicatedContentContainer, out string reason)
    {
        Detach();
        if (!RadarApi.TryConnect(1, 0, this, "example.cockpit-adapter", out _session, out reason)) return false;
        _presentation = _session!.CreatePresentation("primary-mfd");
        CommandResult result = _presentation.TryAcquireDisplay(dedicatedContentContainer, out _display);
        if (!result.Succeeded) { reason = result.Reason; Detach(); return false; }
        // Acquire/validate the mount before subscribing; callbacks must not issue commands.
        _subscription = _session.Subscribe(change =>
        {
            _refreshLegends = true;
            if ((change.Kind & RadarChangeKind.Disconnected) != 0) _disconnected = true;
        });
        return true;
    }
    private void Update()
    {
        if (_disconnected) { Detach(); return; }
        if (_refreshLegends && _presentation != null)
        {
            _refreshLegends = false;
            DrawInformationalLegends?.Invoke(_presentation.Page);
        }
        // The host observes display lifecycle notifications and Output.Status to
        // handle aircraft/profile changes. Do not automatically retry a failed mount each frame.
    }
    // Called from physical BEZEL hit testing, never from a touchscreen overlay.
    public void BezelPressed(string functionId)
    {
        if (_presentation == null) return;
        _pressedFunction = functionId;
        _pressedRevision = _presentation.Page.FunctionRevision;
    }
    public CommandResult BezelReleased(bool pointerStillOverSameButton)
    {
        string? function = _pressedFunction; _pressedFunction = null;
        if (!pointerStillOverSameButton || function == null || _presentation == null)
            return new CommandResult(CommandStatus.Unavailable, "Gesture cancelled");
        return _presentation.ExecuteFunction(function, _pressedRevision);
    }
    public void CancelGesture() => _pressedFunction = null;
    public void SetRadarPageVisible(bool visible) { CancelGesture(); _display?.SetVisible(visible); }
    public void SetMouseContext(bool cockpitInteraction, bool modalMenu)
    {
        _session?.SetInputContext(modalMenu ? RadarInputContext.Modal :
            cockpitInteraction ? RadarInputContext.CockpitPointer : RadarInputContext.Normal);
    }
    private void OnDisable() => Detach();
    public void Detach()
    {
        CancelGesture();
        _subscription?.Dispose(); _subscription = null;
        _display?.Dispose(); _display = null;
        _presentation?.Dispose(); _presentation = null;
        IRadarSession? old = _session; _session = null; old?.Dispose();
        _disconnected = false; _refreshLegends = false;
    }
}
