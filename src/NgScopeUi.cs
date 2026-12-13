using UnityEngine;

namespace RDA
{
    internal static class NgScopeUi
    {
        internal static void Draw(Rect area, ContactProvider contacts, ModeState modes, RwrPanel rwr)
        {
            NgTargeting? ng = NgTargeting.Current;
            if (ng == null) return;
            ScopeDraw.PanelFill(area);
            float w = area.width;
            GUI.Label(new Rect(10, 6, w - 20, 22), "RADAR-NG  " + modes.PageLabel + "  " +
                modes.Waveform + "  " + modes.DisplayRangeKm().ToString("0.#") + " km", ScopeDraw.HeaderStyle);
            // One compact row scales to the existing popout width; cockpit remains a display-only page.
            float controlWidth = (w - 20) / 7;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && ng.Active && Application.isFocused && Time.timeScale > 0;
            if (GUI.Button(new Rect(10, 32, controlWidth-3, 23), modes.DomainLabel)) ng.ToggleDomain();
            if (GUI.Button(new Rect(10+controlWidth, 32, controlWidth-3, 23), "RNG -")) modes.StepRange(-1);
            if (GUI.Button(new Rect(10+2*controlWidth, 32, controlWidth-3, 23), "RNG +")) modes.StepRange(1);
            if (GUI.Button(new Rect(10+3*controlWidth, 32, controlWidth-3, 23), "MODE")) modes.Cycle(1);
            if (GUI.Button(new Rect(10+4*controlWidth, 32, controlWidth-3, 23), "WAVE")) modes.CycleWaveform();
            if (GUI.Button(new Rect(10+5*controlWidth, 32, controlWidth-3, 23), ng.Focused ? "CUR ON" : "CUR OFF")) ng.Focused = !ng.Focused;
            GUI.enabled = enabled;
            if (GUI.Button(new Rect(10+6*controlWidth, 32, controlWidth-3, 23), "Bindings")) { if (NgInput.Current != null) NgInput.Current.Open = true; }
            float bottom = area.height - 104;
            Rect scope = new Rect(10, 62, w - 105, Mathf.Max(120, bottom - 66));
            Vector2 center = scope.center;
            float radius = Mathf.Min(scope.width, scope.height) * .46f;
            Color grid = ScopeDraw.PhosphorDim;
            for (int i = 1; i <= 4; i++) ScopeDraw.Circle(center, radius * i / 4, grid, 1);
            ScopeDraw.Line(center - Vector2.right * radius, center + Vector2.right * radius, grid, 1);
            ScopeDraw.Line(center - Vector2.up * radius, center + Vector2.up * radius, grid, 1);
            float heading = Config.NorthUp.Value ? contacts.OwnshipHeadingDeg : 0;
            ScopeDraw.Line(center, Polar(center, 7, heading), ScopeDraw.Phosphor, 2);
            if (contacts.RadarPowered && modes.Mode != RadarMode.Standby)
            {
                float az = heading + modes.EffectiveScanCenterAzimuthDeg();
                // Sensor range and screen zoom are independent. Native cone is shown solid,
                // the pilot display search volume as a dimmer pair of lines.
                float sensorRadius = radius * Mathf.Clamp01(contacts.HardwareRangeMeters / (modes.DisplayRangeKm() * 1000));
                ScopeDraw.Line(center, Polar(center, sensorRadius, heading - contacts.HardwareHalfFovDeg), grid, 1);
                ScopeDraw.Line(center, Polar(center, sensorRadius, heading + contacts.HardwareHalfFovDeg), grid, 1);
                float displayRadius = radius * Mathf.Clamp01(modes.DisplayScanRangeMeters(contacts.HardwareRangeMeters) / (modes.DisplayRangeKm() * 1000));
                ScopeDraw.Line(center, Polar(center, displayRadius, az - contacts.EffectiveHalfFovDeg()), grid, 1);
                ScopeDraw.Line(center, Polar(center, displayRadius, az + contacts.EffectiveHalfFovDeg()), grid, 1);
                ScopeDraw.Line(center, Polar(center, displayRadius, az + modes.ScanAzimuthDeg), ScopeDraw.Phosphor, 1.4f);
            }
            int drawn = 0;
            foreach (RadarContact c in contacts.Contacts)
            {
                if (!ng.Project(c, out float x, out float y)) continue;
                Vector2 pos = center + new Vector2(x, -y) * radius;
                Color color = c.PositionQuality != PositionQuality.Fresh ? ScopeDraw.AmberLock :
                    c.Iff == IffRelation.Foe ? Config.FoeColor : c.Iff == IffRelation.Friend ? Config.FriendColor : Config.UnknownColor;
                if (c.PositionQuality != PositionQuality.Fresh || c.FromDatalink)
                {
                    float size = c.PositionQuality == PositionQuality.Fresh ? 3 :
                        3 + Mathf.Clamp(c.TrackAgeSec - NgConfig.FreshSeconds.Value,0,6)*.4f;
                    ScopeDraw.Border(new Rect(pos.x-size,pos.y-size,size*2,size*2),color,1);
                }
                else ScopeDraw.Dot(pos, 4, color);
                if (ng.IsSelected(c.Id)) ScopeDraw.Diamond(pos, ng.PrimaryId == c.Id ? 8 : 6, ScopeDraw.AmberLock);
                if (ng.Cursor.Preview == c.Id) ScopeDraw.CornerBrackets(new Rect(pos.x-10, pos.y-10, 20, 20), Color.white, 5, 1);
                if (++drawn >= 256) break;
            }
            if (ng.Focused)
            {
                Vector2 pos = center + new Vector2(ng.Cursor.X, -ng.Cursor.Y) * radius;
                Color previous = GUI.color;
                for (int pass = 0; pass < 2; pass++)
                {
                    GUI.color = pass == 0 ? Color.black : Color.white;
                    for (int i = 0; i < NgCursorGlyph.StrokeCount; i++)
                    {
                        CursorStroke stroke = NgCursorGlyph.Stroke(i);
                        if (pass == 0) stroke = stroke.Expand(NgCursorGlyph.Outline);
                        GUI.DrawTexture(new Rect(pos.x + stroke.X, pos.y + stroke.Y,
                            stroke.Width, stroke.Height), ScopeDraw.Pixel);
                    }
                }
                GUI.color = previous;
            }
            Event ev = Event.current;
            if (UnityEngine.Cursor.visible && scope.Contains(ev.mousePosition) && ng.CanInput &&
                (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag))
            {
                Vector2 pos = (ev.mousePosition - center) / radius;
                if (pos.sqrMagnitude <= 1)
                {
                    ng.Point(pos.x, -pos.y);
                    if (ev.type == EventType.MouseDown)
                    {
                        if (ev.button == 0) ng.SelectPreview();
                        else if (ev.button == 1) ng.Nearby();
                    }
                    ev.Use();
                }
            }
            // Vertical antenna angle tape with numerical angle and target cue.
            float tx = w - 86, ty = scope.y + 105, th = Mathf.Max(50, scope.height - 175);
            Vector2 rwCenter = new Vector2(tx + 27, scope.y + 40);
            ScopeDraw.Circle(rwCenter, 30, grid, 1);
            ScopeDraw.Line(rwCenter, rwCenter - Vector2.up * 30, grid, 1);
            if (Config.ShowRwr.Value)
                foreach (RwrThreat threat in rwr.Threats)
                {
                    if (threat.Flash && ((int)(Time.unscaledTime*3)&1)!=0) continue;
                    ScopeDraw.Diamond(Polar(rwCenter,23,threat.BearingDeg),3,
                        threat.Kind == RwrKind.Missile ? Color.yellow :
                        threat.Kind == RwrKind.Lock ? Config.FoeColor : ScopeDraw.Phosphor);
                }
            GUI.Label(new Rect(tx+5,scope.y+72,68,16),"RWR",ScopeDraw.TinyStyle);
            ScopeDraw.Line(new Vector2(tx,ty), new Vector2(tx,ty+th), grid, 1);
            for (int i = -60; i <= 60; i += 15)
            {
                float y = ty + th * (60-i)/120;
                ScopeDraw.Line(new Vector2(tx-4,y), new Vector2(tx+4,y), grid, 1);
            }
            float cue = ty + th * (60-Mathf.Clamp(modes.AntennaElevationDeg,-60,60))/120;
            ScopeDraw.Line(new Vector2(tx-8,cue), new Vector2(tx+8,cue), ScopeDraw.Phosphor, 2);
            GUI.Label(new Rect(tx-12,ty-20,82,20), "+60", ScopeDraw.TinyStyle);
            GUI.Label(new Rect(tx-12,ty+th,82,20), "-60", ScopeDraw.TinyStyle);
            GUI.Label(new Rect(tx-12,ty+th+18,82,38), "EL " + modes.AntennaElevationDeg.ToString("+0;-0;0") +
                "\n" + modes.ElevationLabel, ScopeDraw.TinyStyle);
            GUI.Label(new Rect(10,bottom-4,w-20,38), ng.Readout, ScopeDraw.TinyStyle);
            float bw = (w - 24) / 5;
            string[] labels = { "Designate", "Nearby", "Next primary", "Remove", "Clear all" };
            for (int i = 0; i < 5; i++)
                if (GUI.Button(new Rect(10+i*bw,bottom+37,bw-3,25),labels[i]))
                {
                    if (i==0) ng.SelectPreview(); if (i==1) ng.Nearby(); if (i==2) ng.NextPrimary();
                    if (i==3) ng.RemovePrimary(); if (i==4) ng.ClearSelections();
                }
            GUI.Label(new Rect(10,bottom+66,w-20,22), NativeRadarAccess.Label(contacts.RadarState) + "  " +
                ng.Status + "  RWR " + rwr.Threats.Count, ScopeDraw.TinyStyle);
            GUI.DragWindow(new Rect(0,0,w,28));
        }
        private static Vector2 Polar(Vector2 center, float radius, float degrees)
        { float a = degrees*Mathf.Deg2Rad; return center + new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*radius; }
    }
}
