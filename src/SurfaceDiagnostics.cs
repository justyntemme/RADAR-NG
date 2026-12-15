using System;
using System.Threading;
using System.IO;
using System.Text;
using BepInEx;
namespace RDA
{
    internal sealed class SurfaceDiagnostics
    {
        private readonly long[] _counts=new long[(int)SurfaceResult.Count];
        private readonly StringBuilder _samples=new StringBuilder(4096);
        private int _sampleCount,_frames,_rays,_yields,_pending,_dropped;
        private readonly string _folder=Path.Combine(Paths.BepInExRootPath,"logs","RADAR-NG");
        private volatile string? _fileError;
        private bool _reportedError;
        private double _totalMs,_maxMs,_maxPass,_gameTotalMs,_gameMaxMs;
        private float _next;
        internal int Queries,Visited;
        internal void Count(SurfaceResult result) { _counts[(int)result]++; }
        internal void Pass(float seconds) { _maxPass=Math.Max(_maxPass,seconds); }
        internal void Result(SurfaceResult result,int id,string type,float range,float az,float el,double signal,string evidence)
        {
            _counts[(int)result]++;
            if(!SurfaceConfig.Diagnostics.Value || !SurfaceConfig.DetailedSamples.Value || _sampleCount>=16) return;
            _sampleCount++;
            _samples.AppendLine(FormattableString.Invariant($"{DateTime.UtcNow:O},sample,{result},{id},{type},{range:0},{az:0.0},{el:0.0},{signal:0.000},{evidence}"));
        }
        internal void Frame(double ms,bool yielded,float gameSeconds)
        { _frames++;_totalMs+=ms;_maxMs=Math.Max(_maxMs,ms);_rays+=Queries;if(yielded)_yields++;
          _gameTotalMs+=gameSeconds*1000;_gameMaxMs=Math.Max(_gameMaxMs,gameSeconds*1000); }
        internal void Tick(float now,string state,int session,int registry,int tracks,float half,float range,float elevation,Aircraft aircraft)
        {
            if(now<_next) return; _next=now+10;
            if(_fileError!=null && !_reportedError) { _reportedError=true; Log.Warn("Surface diagnostics file disabled: "+_fileError); }
            if(SurfaceConfig.Diagnostics.Value)
            {
                var counts=new StringBuilder();
                for(int i=0;i<_counts.Length;i++) counts.Append(' ').Append((SurfaceResult)i).Append('=').Append(_counts[i]);
                string line=FormattableString.Invariant($"[surface-m1] state={state} session={session} aircraft={aircraft.name} aglM={aircraft.radarAlt:0} profile=GENERIC_M1 registry={registry} visited={Visited} tracks={tracks}/256 rangeKm={range/1000:0.0} halfDeg={half:0.0} elevDeg={elevation:0.0} rays={_rays} budgetYields={_yields} registryPassMaxSec={_maxPass:0.00} droppedLogs={_dropped} meanMs={(_frames==0?0:_totalMs/_frames):0.000} maxMs={_maxMs:0.000} gameFrameMeanMs={(_frames==0?0:_gameTotalMs/_frames):0.00} gameFrameMaxMs={_gameMaxMs:0.00}")+counts;
                // Only one immutable batch may be queued. Slow storage drops summaries.
                if(Interlocked.CompareExchange(ref _pending,1,0)==0)
                {
                    string row=FormattableString.Invariant($"{DateTime.UtcNow:O},summary,{state},{session},GENERIC_M1,{range:0},{half:0.0},{elevation:0.0},0,\"{line.Replace("\"","\"\"")}\"\n")+_samples.ToString();
                    ThreadPool.QueueUserWorkItem(_ => Write(line,row));
                }
                else _dropped++;
            }
            Array.Clear(_counts,0,_counts.Length);_samples.Clear();_sampleCount=_frames=_rays=_yields=Visited=0;_totalMs=_maxMs=_maxPass=_gameTotalMs=_gameMaxMs=0;
        }
        private void Write(string line,string rows)
        {
            try
            {
                Log.Info(line);
                if(_fileError!=null) return;
                Directory.CreateDirectory(_folder);
                string path=Path.Combine(_folder,"surface-current.csv");
                if(File.Exists(path) && new FileInfo(path).Length>1024*1024)
                {
                    string previous=Path.Combine(_folder,"surface-previous.csv");
                    if(File.Exists(previous)) File.Delete(previous);
                    File.Move(path,previous);
                }
                if(!File.Exists(path)) File.WriteAllText(path,"utc,kind,result_or_state,id_or_session,type_or_profile,range_m,az_or_half_deg,el_deg,signal,evidence\n");
                File.AppendAllText(path,rows);
            }
            catch(Exception ex) { _fileError=ex.Message; }
            finally { Interlocked.Exchange(ref _pending,0); }
        }
    }
}
