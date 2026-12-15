using UnityEngine;
using RDA.Integration;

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
            float controlWidth = (w - 20) / 8;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && ng.Active && Application.isFocused && Time.timeScale > 0;
            if (GUI.Button(new Rect(10, 32, controlWidth-3, 23), modes.DomainLabel)) RadarControls.Run(RadarCommands.DomainToggle);
            if (GUI.Button(new Rect(10+controlWidth, 32, controlWidth-3, 23), "RNG -")) RadarControls.Run(RadarCommands.RangeDecrease);
            if (GUI.Button(new Rect(10+2*controlWidth, 32, controlWidth-3, 23), "RNG +")) RadarControls.Run(RadarCommands.RangeIncrease);
            if (GUI.Button(new Rect(10+3*controlWidth, 32, controlWidth-3, 23), "MODE")) RadarControls.Run(RadarCommands.ModeCycle);
            if (GUI.Button(new Rect(10+4*controlWidth, 32, controlWidth-3, 23), "WAVE")) RadarControls.Run(RadarCommands.Waveform);
            bool flightEnabled=GUI.enabled;
            GUI.enabled=flightEnabled && RadarControls.Current?.Availability(RadarCommands.WidthCycle).Succeeded==true;
            if (GUI.Button(new Rect(10+5*controlWidth, 32, controlWidth-3, 23), new GUIContent("W "+(contacts.EffectiveHalfFovDeg()*2).ToString("0"),"Cycle display search width"))) RadarControls.Run(RadarCommands.WidthCycle);
            GUI.enabled=flightEnabled;
            if (GUI.Button(new Rect(10+6*controlWidth, 32, controlWidth-3, 23), ng.Focused ? "CUR ON" : "CUR OFF")) RadarControls.Run(RadarCommands.CursorFocus);
            GUI.enabled = enabled;
            if (GUI.Button(new Rect(10+7*controlWidth, 32, controlWidth-3, 23), "Bindings")) RadarControls.Run(RadarCommands.Bindings);
            bool ground=modes.NgModes.Domain==RadarDomain.Surface;
            float bottom = area.height - (ground?142:104);
            Rect scope = new Rect(10, 62, w - 105, Mathf.Max(120, bottom - 66));
            Vector2 center = scope.center;
            float radius = Mathf.Min(scope.width, scope.height) * .46f;
            Color grid = ScopeDraw.PhosphorDim;
            for (int i = 1; i <= 4; i++) ScopeDraw.Circle(center, radius * i / 4, grid, 1);
            ScopeDraw.Line(center - Vector2.right * radius, center + Vector2.right * radius, grid, 1);
            ScopeDraw.Line(center - Vector2.up * radius, center + Vector2.up * radius, grid, 1);
            float heading = Config.NorthUp.Value ? contacts.OwnshipHeadingDeg : 0;
            ScopeDraw.Line(center, Polar(center, 7, heading), ScopeDraw.Phosphor, 2);
            if (modes.UsesSurfaceSensor ? SurfaceSensor.Current?.Scanning==true : contacts.RadarPowered && modes.Mode != RadarMode.Standby)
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
            GroundAttack? attack=GroundAttack.Current;
            if(attack!=null && ground)
            {
                if(attack.Project(attack.Points.Current,out float px,out float py))
                    ScopeDraw.Border(new Rect(center.x+px*radius-5,center.y-py*radius-5,10,10),Color.cyan,2);
                if(attack.Project(attack.Points.Assignment?.Point,out float ax,out float ay))
                    ScopeDraw.Diamond(center+new Vector2(ax,-ay)*radius,9,ScopeDraw.AmberLock);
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
                    RadarControls.Run(RadarCommands.CursorPoint,pos.x,-pos.y);
                    if (ev.type == EventType.MouseDown)
                    {
                        if (ev.button == 0) RadarControls.Run(RadarCommands.Designate);
                        else if (ev.button == 1) RadarControls.Run(RadarCommands.Nearby);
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
            float bw = (w - 24) / 5;
            string[] labels = { "Designate", "Nearby", "Next primary", "Remove", "Clear all" };
            for (int i = 0; i < 5; i++)
                if (GUI.Button(new Rect(10+i*bw,bottom+37,bw-3,25),labels[i]))
                {
                    if (i==0) RadarControls.Run(RadarCommands.Designate); if (i==1) RadarControls.Run(RadarCommands.Nearby); if (i==2) RadarControls.Run(RadarCommands.Next);
                    if (i==3) RadarControls.Run(RadarCommands.Remove); if (i==4) RadarControls.Run(RadarCommands.Clear);
                }
            if(ground)
            {
                string[] pointLabels={"Contact → PT","Cursor → PT","Assign WPN","Unassign","Clear PT"};
                string[] commands={RadarCommands.PointContact,RadarCommands.PointCursor,RadarCommands.PointAssign,RadarCommands.PointUnassign,RadarCommands.PointClear};
                for(int i=0;i<commands.Length;i++)
                {
                    CommandResult available=RadarControls.Current!.Availability(commands[i]);
                    GUI.enabled=enabled && available.Succeeded;
                    if(GUI.Button(new Rect(10+i*bw,bottom+66,bw-3,25),new GUIContent(pointLabels[i],available.Succeeded?pointLabels[i]:available.Reason)))
                        RadarControls.Run(commands[i]);
                }
                GUI.enabled=enabled;
            }
            GUI.Label(new Rect(10,bottom-4,w-20,38), ground && !string.IsNullOrEmpty(GUI.tooltip)?GUI.tooltip:ng.Readout, ScopeDraw.TinyStyle);
            GUI.Label(new Rect(10,bottom+(ground?101:66),w-20,22), NativeRadarAccess.Label(contacts.RadarState) + "  " +
                (ground && SurfaceSensor.Current!=null ? "M1 "+SurfaceSensor.Current.State+"  " : "")+
                ng.Status + "  RWR " + rwr.Threats.Count, ScopeDraw.TinyStyle);
            GUI.DragWindow(new Rect(0,0,w,28));
        }
        private static Vector2 Polar(Vector2 center, float radius, float degrees)
        { float a = degrees*Mathf.Deg2Rad; return center + new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*radius; }
    }
}
