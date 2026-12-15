using System;
using UnityEngine;
using UnityEngine.UI;

namespace RDA
{
    // Presentation only: consumes the same cached contact snapshot and ModeState as RadarGui.
    internal sealed class CockpitMfd : IDisposable
    {
        private readonly ContactProvider _contacts;
        private readonly ModeState _modes;
        private readonly RwrPanel _rwr;
        private object? _aircraft;
        private Component? _cockpit;
        private GameObject? _root;
        private RectTransform? _target;
        private RdaCockpitGraphic? _scope;
        private Text? _header, _settings, _targetInfo, _status;
        private float _nextResolve, _nextRefresh;
        private string? _lastReason;
        private bool _failed;
        private bool _external, _externalVisible;
        internal bool AutomaticSuspended { get; private set; }
        internal bool Failed => _failed || _scope?.Failed == true;
        internal bool HasMount => _root != null && _target != null;
        internal Vector2 OutputSize => _target != null ? _target.rect.size : Vector2.zero;
        internal Rect PlotBounds
        {
            get
            {
                Vector2 size=OutputSize;
                if(size.x<=0 || size.y<=0) return Rect.zero;
                float plotWidth=size.x*.96f*(Config.ShowRwr.Value?.74f:1f), plotHeight=size.y*.66f;
                float radius=Mathf.Min(plotWidth,plotHeight)*.46f;
                return new Rect(.02f+(plotWidth*.5f-radius)/size.x,.18f+(plotHeight*.5f-radius)/size.y,
                    radius*2/size.x,radius*2/size.y);
            }
        }
        internal void SuspendAutomatic(bool suspend)
        { AutomaticSuspended=suspend;if(suspend && _root!=null)_root.SetActive(false); }
        internal void SetExternalVisible(bool visible)
        { _externalVisible=visible;if(!visible && _root!=null)_root.SetActive(false); }
        internal void PrepareExternal(RectTransform parent)
        {
            if(parent==null || parent.GetComponentInParent<Canvas>()==null || parent.rect.width<1 || parent.rect.height<1)
                throw new InvalidOperationException("Mount requires a sized RectTransform under a live Canvas");
            _external=true;_externalVisible=false;_aircraft=_contacts.Player;_target=parent;_cockpit=parent;
            try { Build(parent);_root!.SetActive(false); }
            catch { Dispose();throw; }
        }

        internal CockpitMfd(ContactProvider contacts, ModeState modes, RwrPanel rwr)
        { _contacts = contacts; _modes = modes; _rwr = rwr; }

        internal bool Visible => _root != null && _root.activeInHierarchy && _scope != null &&
            _scope.HasRendered && !_scope.canvasRenderer.cull && !_scope.Failed && !_failed;

        internal void Tick()
        {
            object? aircraft = _contacts.InMission ? _contacts.Player : null;
            if (!ReferenceEquals(aircraft, _aircraft))
            {
                Dispose();
                if(_external){_failed=true;return;}
                _aircraft = aircraft;
                _nextResolve = 0;
                _failed = false;
                _lastReason = null;
            }
            bool requested = (_external ? _externalVisible : Config.PreferCockpitMfd.Value && !AutomaticSuspended) && Config.ShowWindow.Value && _contacts.ShouldDrawHud;
            if (aircraft == null || !requested)
            {
                if (_root != null) _root.SetActive(false);
                return;
            }
            if (_failed) return;
            try
            {
                if (_root == null || _target == null || _cockpit == null)
                {
                    if(_external)throw new InvalidOperationException("External mount was destroyed");
                    if (Time.unscaledTime < _nextResolve) return;
                    _nextResolve = Time.unscaledTime + 2f;
                    Dispose();
                    _target = CockpitScreenResolver.Resolve(aircraft, out _cockpit, out string reason);
                    if (_lastReason != reason) { Log.Info("Cockpit radar: " + reason); _lastReason = reason; }
                    if (_target == null) return;
                    Build(_target);
                    _nextRefresh = 0;
                }
                if (_root == null || _scope == null || _target == null) return;
                if (_scope.Failed) throw new InvalidOperationException("Native radar graphic failed");
                if (!_root.activeSelf) _root.SetActive(true);
                if (_root.transform.GetSiblingIndex() != _target.childCount - 1) _root.transform.SetAsLastSibling();
                // Keep feeding a newly attached page before its first mesh is built.
                // Only a rendered, unculled page may suppress the fallback popout.
                if (!_root.activeInHierarchy || Time.unscaledTime < _nextRefresh) return;
                _nextRefresh = Time.unscaledTime + 1f / Mathf.Clamp(Config.CockpitRefreshHz.Value, 5f, 30f);
                long started = PerformanceStats.Begin();
                try { Refresh(); }
                finally { PerformanceStats.End(PerfPhase.CockpitUpdate, started); }
            }
            catch (Exception ex)
            {
                Dispose();
                _failed = true;
                Log.Warn("Cockpit radar unavailable; retaining popout: " + ex.Message);
            }
        }

        private void Build(RectTransform parent)
        {
            _root = new GameObject("RADAR-NG Cockpit Page", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _root.layer = parent.gameObject.layer;
            var rect = (RectTransform)_root.transform;
            rect.SetParent(parent, false);
            Stretch(rect, Vector2.zero, Vector2.one);
            var background = _root.GetComponent<Image>();
            background.color = new Color(0.005f, 0.012f, 0.008f, 1f);
            background.raycastTarget = false;
            ConfigureClipping(parent);

            var plot = new GameObject("Radar Scope", typeof(RectTransform), typeof(CanvasRenderer), typeof(RdaCockpitGraphic));
            plot.layer = parent.gameObject.layer;
            plot.transform.SetParent(rect, false);
            Stretch((RectTransform)plot.transform, new Vector2(.02f, .18f), new Vector2(.98f, .84f));
            _scope = plot.GetComponent<RdaCockpitGraphic>();
            _scope.raycastTarget = false;
            _scope.Initialize(_contacts, _modes, _rwr);

            Font font;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            if (font == null) throw new InvalidOperationException("No cockpit font available");
            int size = Mathf.Clamp(Mathf.RoundToInt(parent.rect.height * .043f), 10, 28);
            _header = Label(rect, font, size, .91f, .99f, TextAnchor.MiddleLeft);
            _settings = Label(rect, font, Mathf.Max(9, size - 1), .84f, .92f, TextAnchor.MiddleLeft);
            _targetInfo = Label(rect, font, Mathf.Max(9, size - 1), .07f, .18f, TextAnchor.MiddleLeft);
            _status = Label(rect, font, Mathf.Max(9, size - 1), .00f, .08f, TextAnchor.MiddleLeft);
            Log.Info("Cockpit radar mounted: " + parent.name + " " + parent.rect.width.ToString("0") + "x" + parent.rect.height.ToString("0"));
        }

        private void ConfigureClipping(RectTransform parent)
        {
            Canvas? canvas = parent.GetComponentInParent<Canvas>();
            Transform basis = canvas != null ? canvas.rootCanvas.transform : parent;
            Vector3 right = basis.InverseTransformVector(parent.TransformVector(Vector3.right));
            Vector3 up = basis.InverseTransformVector(parent.TransformVector(Vector3.up));
            bool aligned = right.x > 0 && up.y > 0 &&
                Mathf.Abs(right.y) <= right.magnitude * .0001f &&
                Mathf.Abs(up.x) <= up.magnitude * .0001f;
            if (aligned)
            {
                _root!.AddComponent<RectMask2D>();
                return;
            }

            // FS-41 Eclipse: Canvas/Mask is axis-aligned, but RadarPanel rotates its
            // descendants -90 degrees. RectMask2D computes its canvas rect from
            // corners 0 and 2; adding one here produces a negative height and culls
            // the entire page. Its existing native mask already bounds this screen.
            RectMask2D? nativeMask = parent.GetComponentInParent<RectMask2D>();
            if (nativeMask != null && nativeMask.isActiveAndEnabled)
            {
                Log.Info("Cockpit radar clipping: native mask for rotated panel");
                return;
            }

            // For rotated panels without a native rectangular mask, stencil clipping
            // follows the actual page polygon instead of assuming canvas-aligned axes.
            _root!.AddComponent<Mask>().showMaskGraphic = true;
            Log.Info("Cockpit radar clipping: stencil mask for rotated panel");
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; }

        private static Text Label(RectTransform parent, Font font, int size, float bottom, float top, TextAnchor alignment)
        {
            var go = new GameObject("Readout", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform, new Vector2(.025f, bottom), new Vector2(.975f, top));
            Text label = go.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = ScopeDraw.Phosphor;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.supportRichText = false;
            return label;
        }

        private void Refresh()
        {
            _scope!.SetVerticesDirty();
            _header!.text = _modes.PageLabel + "  " + _modes.Waveform + "   " + _modes.DisplayRangeKm().ToString("0.#") + " km";
            _settings!.text = "EL " + _modes.AntennaElevationDeg.ToString("+0;-0;0") +
                " " + _modes.ElevationLabel + "  SCN " + _modes.EffectiveScanCenterAzimuthDeg().ToString("+0;-0;0") +
                (Config.NorthUp.Value ? "  N-UP" : "  HDG-UP");
            RadarContact? primary = null;
            foreach (RadarContact c in _contacts.Contacts)
                if (_modes.LockedContactId == c.Id) { primary = c; break; }
            _targetInfo!.text = primary == null ? (_modes.Locked ? "TRACK UNAVAILABLE" : "NO TARGET") :
                Short(primary.Label) + "  " + (primary.RangeMeters / 1000f).ToString("0.0") + " km\n" +
                "ALT " + primary.AltitudeMeters.ToString("0") + " m  AZ " + primary.AzimuthDeg.ToString("+0;-0;0");
            if (NgConfig.Manual.Value && NgTargeting.Current != null) _targetInfo!.text = NgTargeting.Current.Readout;
            string state = _modes.Mode == RadarMode.Standby ? "RDA STBY" : NativeRadarAccess.Label(_contacts.RadarState);
            if (_modes.UsesSurfaceSensor && SurfaceSensor.Current!=null) state="M1 "+SurfaceSensor.Current.State;
            _status!.text = state + "  " + _contacts.Contacts.Count + "  DL " + _contacts.DatalinkCount +
                (Config.ShowRwr.Value ? "  RWR " + _rwr.Threats.Count : "") +
                (NgConfig.Manual.Value && NgTargeting.Current != null ? "  " + NgTargeting.Current.Status : "") +
                (Config.AirDisplayRangeKm.Value > 0f ? "  AIR CAP " + Config.AirDisplayRangeKm.Value.ToString("0") : "");
            if (NgConfig.Manual.Value && NgTargeting.Current != null)
                _status!.text = state + " S" + NgTargeting.Current.SelectedCount + "/" + NgTargeting.Current.Limit +
                    " D" + _contacts.DatalinkCount + " R" + _rwr.Threats.Count +
                    (NgTargeting.Current.Focused ? "" : " CUR OFF");
        }

        private static string Short(string text) => text.Length <= 22 ? text : text.Substring(0, 21) + "~";

        public void Dispose()
        {
            // Destroy only our presentation objects. Native detectors, target cameras,
            // adjacent screens and the shared cockpit render texture remain owned by the game.
            if (_root != null) { _root.SetActive(false); UnityEngine.Object.Destroy(_root); }
            _root = null;
            _target = null;
            _cockpit = null;
            _scope = null;
            _header = _settings = _targetInfo = _status = null;
        }
    }
}
