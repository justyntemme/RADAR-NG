namespace RDA.Integration
{
    internal static class RadarInputGate
    {
        internal static bool AllowHotas(bool focused,bool running,bool modal,bool mouseCursorVisible,bool cockpitPointer)
            => focused && running && !modal && (!mouseCursorVisible || cockpitPointer);
    }
}
