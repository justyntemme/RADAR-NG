using System;
using UnityEngine;
using UnityEngine.UI;

namespace RDA
{
    // One retained Unity UI mesh, rebuilt only when CockpitMfd requests a refresh.
    // No IMGUI capture, browser, additional camera, scene scan or per-frame texture upload.
    internal sealed class RdaCockpitGraphic : MaskableGraphic
    {
        private ContactProvider? _contacts;
        private ModeState? _modes;
        private RwrPanel? _rwr;
        internal bool Failed { get; private set; }
        internal bool HasRendered { get; private set; }

        internal void Initialize(ContactProvider contacts, ModeState modes, RwrPanel rwr)
        { _contacts = contacts; _modes = modes; _rwr = rwr; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            HasRendered = false;
            if (_contacts == null || _modes == null || _rwr == null || Failed) return;
            long started = PerformanceStats.Begin();
            try
            {
                Plot(vh);
                HasRendered = vh.currentVertCount > 0;
            }
            catch (Exception ex)
            {
                vh.Clear();
                Failed = true;
                Log.Warn("Cockpit radar draw failed; popout will resume: " + ex.Message);
            }
            finally { PerformanceStats.End(PerfPhase.CockpitMesh, started); }
        }

        private void Plot(VertexHelper vh)
        {
            Rect area = rectTransform.rect;
            bool withRwr = Config.ShowRwr.Value;
            float mainWidth = area.width * (withRwr ? .74f : 1f);
            Vector2 center = new Vector2(area.xMin + mainWidth * .5f, area.center.y);
            float radius = Mathf.Min(mainWidth, area.height) * .46f;
            if (radius < 1f) return;
            Color grid = new Color(.08f, .48f, .22f, 1f);
            Color bright = ScopeDraw.Phosphor;
            float range = Mathf.Max(100f, _modes!.DisplayRangeKm() * 1000f);
            float half = Mathf.Max(1f, _contacts!.EffectiveHalfFovDeg());
            bool ag = !NgConfig.Manual.Value && _modes.Mode == RadarMode.Acm && !_modes.Locked;
            bool north = Config.NorthUp.Value;
            bool scanning = _contacts.EngineRunning && _contacts.RadarPowered && _modes.Mode != RadarMode.Standby;
            if (_modes.UsesSurfaceSensor) scanning=SurfaceSensor.Current?.Scanning==true;

            if (ag)
            {
                Box(vh, center, radius, grid);
                for (int i = 1; i < 4; i++)
                {
                    float y = center.y - radius + radius * .5f * i;
                    Line(vh, new Vector2(center.x - radius, y), new Vector2(center.x + radius, y), grid);
                }
                if (scanning)
                {
                    float x = center.x + Mathf.Clamp(_modes.ScanAzimuthDeg / half, -1f, 1f) * radius;
                    Line(vh, new Vector2(x, center.y - radius), new Vector2(x, center.y + radius), bright);
                }
            }
            else
            {
                for (int i = 1; i <= 4; i++) Ring(vh, center, radius * i / 4f, grid);
                Line(vh, center - new Vector2(radius, 0), center + new Vector2(radius, 0), grid);
                Line(vh, center - new Vector2(0, radius), center + new Vector2(0, radius), grid);
                float heading = north ? _contacts.OwnshipHeadingDeg : 0;
                float coneCenter = heading + _modes.EffectiveScanCenterAzimuthDeg();
                if (scanning)
                {
                    float sensorRadius = NgConfig.Manual.Value ? radius * Mathf.Clamp01(_modes.DisplayScanRangeMeters(_contacts.HardwareRangeMeters) / range) : radius;
                    Line(vh, center, Polar(center, sensorRadius, coneCenter - half), grid);
                    Line(vh, center, Polar(center, sensorRadius, coneCenter + half), grid);
                    Line(vh, center, Polar(center, sensorRadius, coneCenter + _modes.ScanAzimuthDeg), bright);
                }
                Vector2 nose = Polar(center, 5f, heading);
                Line(vh, nose, Polar(center, 4f, heading + 135), bright, 1.4f);
                Line(vh, nose, Polar(center, 4f, heading - 135), bright, 1.4f);
            }

            NgTargeting? ng = NgConfig.Manual.Value ? NgTargeting.Current : null;
            if (ng != null)
            {
                float tx = area.xMin + 5f;
                Line(vh, new Vector2(tx, center.y-radius), new Vector2(tx,center.y+radius), grid);
                for (int angle=-60; angle<=60; angle+=15)
                {
                    float y = center.y + angle / 60f * radius;
                    Line(vh,new Vector2(tx-2,y),new Vector2(tx+2,y),grid);
                }
                float elY = center.y + Mathf.Clamp(_modes.AntennaElevationDeg / 60f,-1,1)*radius;
                Line(vh,new Vector2(tx-4,elY),new Vector2(tx+5,elY),bright,2);
                float low = center.y + Mathf.Clamp((_modes.AntennaElevationDeg-half)/60f,-1,1)*radius;
                float high = center.y + Mathf.Clamp((_modes.AntennaElevationDeg+half)/60f,-1,1)*radius;
                Line(vh,new Vector2(tx+4,low),new Vector2(tx+4,high),grid,2);
            }
            int drawn = 0;
            foreach (RadarContact contact in _contacts.Contacts)
            {
                bool locked = contact.Locked || _modes.IsLockedContact(contact.Id);
                if (_contacts.IsOwnshipOrCrewContact(contact) || (contact.PdAspectDimmed && !locked)) continue;
                if (_modes.Mode == RadarMode.Standby && !contact.FromDatalink) continue;
                Vector2 point;
                if (ng != null)
                {
                    if (!ng.Project(contact, out float x, out float y)) continue;
                    point = center + new Vector2(x, y) * radius;
                }
                else if (ag)
                {
                    if (contact.Kind == ContactKind.Air || contact.Kind == ContactKind.Missile ||
                        !_contacts.PassesAcmAltitudeGate(contact)) continue;
                    float bearing = ContactProvider.Normalize180(contact.AzimuthDeg - _modes.EffectiveScanCenterAzimuthDeg());
                    if (Mathf.Abs(bearing) > half || contact.RangeMeters < 0 || contact.RangeMeters > range) continue;
                    point = center + new Vector2(bearing / half, 2f * contact.RangeMeters / range - 1f) * radius;
                }
                else
                {
                    if (!CockpitScopeMath.Ppi(contact.RangeMeters, range,
                        north ? contact.AbsoluteBearingDeg : contact.AzimuthDeg, out float x, out float y)) continue;
                    point = center + new Vector2(x, y) * radius;
                }
                Color tint = locked ? Config.LockColor : contact.Iff switch
                {
                    IffRelation.Foe => Config.FoeColor,
                    IffRelation.Friend => Config.FriendColor,
                    IffRelation.Neutral => Config.NeutralColor,
                    _ => Config.UnknownColor
                };
                if (contact.PositionQuality != PositionQuality.Fresh || contact.PdAspectDimmed) tint *= .5f;
                tint.a = 1f;
                if (ng != null && contact.PositionQuality != PositionQuality.Fresh)
                    Box(vh, point, 3f + Mathf.Clamp(contact.TrackAgeSec - NgConfig.FreshSeconds.Value, 0, 6) * .4f, ScopeDraw.AmberLock);
                else if (locked) Diamond(vh, point, 4f, tint);
                else if (contact.FromDatalink) Box(vh, point, 2.5f, tint);
                else if (contact.Kind == ContactKind.Missile) Diamond(vh, point, 2.5f, tint);
                else Quad(vh, point - Vector2.one * 2f, point + Vector2.one * 2f, tint);
                if (ng != null && ng.IsSelected(contact.Id))
                    Diamond(vh,point,ng.PrimaryId == contact.Id ? 6f : 4.5f,ScopeDraw.AmberLock);
                if (ng != null && ng.Cursor.Preview == contact.Id) Box(vh,point,7f,Color.white);
                if (++drawn >= 256) break;
            }

            GroundAttack? attack=ng==null?null:GroundAttack.Current;
            if(attack!=null)
            {
                if(attack.Project(attack.Points.Current,out float px,out float py))
                    Box(vh,center+new Vector2(px,py)*radius,5,Color.cyan);
                if(attack.Project(attack.Points.Assignment?.Point,out float ax,out float ay))
                    Diamond(vh,center+new Vector2(ax,ay)*radius,8,ScopeDraw.AmberLock);
            }
            if (withRwr)
            {
                float split = area.xMin + mainWidth;
                Line(vh, new Vector2(split, area.yMin), new Vector2(split, area.yMax), grid);
                Vector2 rwCenter = new Vector2((split + area.xMax) * .5f, area.center.y);
                float rwRadius = Mathf.Min((area.xMax - split) * .44f, area.height * .35f);
                Ring(vh, rwCenter, rwRadius, grid);
                Line(vh, rwCenter, rwCenter + new Vector2(0, rwRadius), grid);
                foreach (RwrThreat threat in _rwr!.Threats)
                {
                    if (threat.Flash && ((int)(Time.unscaledTime * 3f) & 1) != 0) continue;
                    Vector2 point = Polar(rwCenter, rwRadius * .76f, threat.BearingDeg);
                    Color tint = threat.Kind == RwrKind.Missile ? Color.yellow :
                        threat.Kind == RwrKind.Lock ? Config.FoeColor : bright;
                    if (threat.Kind == RwrKind.Lock || threat.Kind == RwrKind.Missile) Diamond(vh, point, 3f, tint);
                    else Box(vh, point, 2f, tint);
                }
            }

            // Last in the scope mesh: contacts, rings and selection brackets cannot
            // cover the cursor. Always draw while focused, even when stationary or
            // over empty scope; no blink, sweep or preview condition controls it.
            if (ng?.Focused == true)
            {
                Vector2 cursor = center + new Vector2(ng.Cursor.X, ng.Cursor.Y) * radius;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < NgCursorGlyph.StrokeCount; i++)
                    {
                        CursorStroke stroke = NgCursorGlyph.Stroke(i);
                        if (pass == 0) stroke = stroke.Expand(NgCursorGlyph.Outline);
                        Vector2 min = cursor + new Vector2(stroke.X, stroke.Y);
                        Quad(vh, min, min + new Vector2(stroke.Width, stroke.Height),
                            pass == 0 ? Color.black : Color.white);
                    }
            }
        }

        private static Vector2 Polar(Vector2 center, float radius, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return center + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
        }

        private static void Ring(VertexHelper vh, Vector2 center, float radius, Color color)
        {
            Vector2 last = Polar(center, radius, 0);
            for (int i = 1; i <= 64; i++)
            {
                Vector2 next = Polar(center, radius, i * 360f / 64);
                Line(vh, last, next, color);
                last = next;
            }
        }

        private static void Box(VertexHelper vh, Vector2 center, float radius, Color color)
        {
            Vector2 a = center + new Vector2(-radius, -radius), b = center + new Vector2(radius, -radius);
            Vector2 c = center + new Vector2(radius, radius), d = center + new Vector2(-radius, radius);
            Line(vh, a, b, color); Line(vh, b, c, color); Line(vh, c, d, color); Line(vh, d, a, color);
        }

        private static void Diamond(VertexHelper vh, Vector2 center, float radius, Color color)
        {
            Vector2 a = center + new Vector2(0, radius), b = center + new Vector2(radius, 0);
            Vector2 c = center + new Vector2(0, -radius), d = center + new Vector2(-radius, 0);
            Line(vh, a, b, color); Line(vh, b, c, color); Line(vh, c, d, color); Line(vh, d, a, color);
        }

        private static void Quad(VertexHelper vh, Vector2 min, Vector2 max, Color color)
        {
            int n = vh.currentVertCount;
            vh.AddVert(min, color, Vector2.zero);
            vh.AddVert(new Vector2(min.x, max.y), color, Vector2.zero);
            vh.AddVert(max, color, Vector2.zero);
            vh.AddVert(new Vector2(max.x, min.y), color, Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n + 2, n + 3, n);
        }

        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, Color color, float width = 1f)
        {
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < .00001f) return;
            Vector2 normal = new Vector2(-delta.y, delta.x).normalized * (width * .5f);
            int n = vh.currentVertCount;
            vh.AddVert(a - normal, color, Vector2.zero); vh.AddVert(a + normal, color, Vector2.zero);
            vh.AddVert(b + normal, color, Vector2.zero); vh.AddVert(b - normal, color, Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n + 2, n + 3, n);
        }
    }
}
