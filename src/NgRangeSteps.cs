namespace RDA
{
    internal static class NgRangeSteps
    {
        internal static readonly float[] Steps={5f,10f,20f,40f,80f,160f,240f};
        internal static float Next(float current,int direction)
        {
            if(direction>0){foreach(float step in Steps)if(step>current+.001f)return step;}
            if(direction<0){for(int i=Steps.Length-1;i>=0;i--)if(Steps[i]<current-.001f)return Steps[i];}
            return current;
        }
    }
}
