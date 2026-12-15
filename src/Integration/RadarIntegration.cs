using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace RDA.Integration
{
    internal sealed class RadarIntegration : IDisposable
    {
        private readonly RadarControls _controls;
        private readonly CockpitMfd _automatic;
        private readonly Func<CockpitMfd> _createView;
        private readonly List<Session> _sessions=new List<Session>(8);
        private readonly int _thread=Thread.CurrentThread.ManagedThreadId;
        private DisplayLease? _lease;
        private bool _disposed,_notifying;
        private float _nextPublish;
        private long _stateRevision,_displayGeneration;
        private RadarChangeKind _pending;
        internal RadarSnapshot Snapshot { get; private set; }
        internal bool OwnsCockpit => _lease?.IsValid == true;
        internal bool AllowsCockpitPointer => HasContext(RadarInputContext.CockpitPointer) && !HasContext(RadarInputContext.Modal);
        internal bool Modal => HasContext(RadarInputContext.Modal);
        internal RadarIntegration(RadarControls controls,CockpitMfd automatic,Func<CockpitMfd> createView)
        { _controls=controls;_automatic=automatic;_createView=createView;Snapshot=controls.Capture(); }
        private bool HasContext(RadarInputContext context)
        {
            foreach(Session s in _sessions) if(s.IsConnected && s.Context==context) return true;
            return false;
        }
        internal bool Connect(Behaviour owner,string id,out IRadarSession? session,out string reason)
        {
            session=null;reason="";
            if(Thread.CurrentThread.ManagedThreadId!=_thread){reason="Connect on Unity's main thread";return false;}
            if(_disposed || _notifying || !NgConfig.Manual.Value){reason="Integration is not available";return false;}
            if(owner==null || !owner.isActiveAndEnabled || string.IsNullOrWhiteSpace(id) || id.Length>128)
            {reason="An active owner and consumer ID are required";return false;}
            if(_sessions.Count>=8){reason="Integration session limit reached";return false;}
            Refresh();
            var s=new Session(this,owner,id);_sessions.Add(s);session=s;return true;
        }
        internal CommandResult Guard(Session session)
        {
            if(Thread.CurrentThread.ManagedThreadId!=_thread)return new CommandResult(CommandStatus.WrongThread,"Call on Unity's main thread");
            if(_disposed || !session.IsConnected)return new CommandResult(CommandStatus.Disconnected,"Session owner is disabled or disconnected");
            if(_notifying)return new CommandResult(CommandStatus.Busy,"Issue commands outside notification callbacks");
            return new CommandResult(CommandStatus.Applied);
        }
        private void Refresh()
        {
            RadarSnapshot next=_controls.Capture();
            if(next!=(Snapshot with { Revision=0 }))
            {
                if(next.Capabilities!=Snapshot.Capabilities)_pending|=RadarChangeKind.Capabilities;
                Snapshot=next with { Revision=++_stateRevision };_pending|=RadarChangeKind.State;
            }
            foreach(Session s in _sessions)
                foreach(Presentation p in s.Presentations)
                    if(p.Model.Refresh(Snapshot,_controls.Availability))_pending|=RadarChangeKind.Pages;
        }
        internal void Tick()
        {
            if(_disposed)return;
            for(int i=_sessions.Count-1;i>=0;i--)if(!_sessions[i].IsConnected)_sessions[i].Dispose();
            if(_sessions.Count==0 && _lease==null)return;
            _lease?.Tick();
            // Bound telemetry/label updates; commands still recheck live eligibility synchronously.
            if(Time.unscaledTime<_nextPublish)return;
            _nextPublish=Time.unscaledTime+.1f;
            Refresh();
            if(_pending==RadarChangeKind.None)return;
            RadarChangeKind changes=_pending;_pending=RadarChangeKind.None;
            var notification=new RadarChange(changes,Snapshot);
            Session[] clients=_sessions.ToArray();
            _notifying=true;
            try { foreach(Session s in clients)if(s.IsConnected)s.Notify(notification); }
            finally { _notifying=false; }
        }
        private CommandResult Acquire(Presentation p,RectTransform container,out IRadarDisplayLease? lease)
        {
            lease=null;
            CommandResult guard=p.Guard();if(!guard.Succeeded)return guard;
            if(_lease!=null)return new CommandResult(CommandStatus.Busy,"Another presentation owns the radar cockpit page");
            Refresh();
            if(!Snapshot.Available)return new CommandResult(CommandStatus.Unavailable,"Enter an aircraft with NG enabled first");
            if(container==null || !container.gameObject.activeInHierarchy)return new CommandResult(CommandStatus.InvalidArgument,"The mount container must be active during attachment");
            CockpitMfd view=_createView();
            try
            {
                // Prepare first; a failure cannot disturb the existing standalone mount.
                view.PrepareExternal(container);
                var candidate=new DisplayLease(this,p,view,container,Snapshot.AircraftGeneration,++_displayGeneration);
                _automatic.SuspendAutomatic(true);
                _lease=candidate;lease=candidate;
                candidate.Show=true;view.SetExternalVisible(true);
                _pending|=RadarChangeKind.Display;
                return new CommandResult(CommandStatus.Applied);
            }
            catch(Exception ex)
            {view.Dispose();_automatic.SuspendAutomatic(false);return new CommandResult(CommandStatus.Failed,"Mount failed: "+ex.Message);}
        }
        private void Release(DisplayLease lease,bool failed=false)
        {
            if(_lease!=lease)return;
            _lease=null;lease.Released=true;lease.View.Dispose();
            lease.Last=lease.Last with { Status=failed?DisplayStatus.Failed:DisplayStatus.Released };
            _automatic.SuspendAutomatic(false);_pending|=RadarChangeKind.Display;
        }
        public void Dispose()
        {
            if(_disposed)return;
            foreach(Session s in _sessions.ToArray())s.Dispose();
            if(_lease!=null)Release(_lease);
            _disposed=true;
        }

        internal sealed class Session : IRadarSession
        {
            internal readonly RadarIntegration Hub;
            private readonly Behaviour _owner;
            private readonly string _id;
            private bool _disposed;
            internal RadarInputContext Context;
            internal readonly List<Presentation> Presentations=new List<Presentation>(4);
            private readonly List<Subscription> _listeners=new List<Subscription>(8);
            internal Session(RadarIntegration hub,Behaviour owner,string id){Hub=hub;_owner=owner;_id=id;}
            public bool IsConnected => !_disposed && !Hub._disposed && _owner!=null && _owner.isActiveAndEnabled;
            public RadarSnapshot Snapshot=>Hub.Snapshot;
            public IReadOnlyList<CommandSpec> Commands=>RadarControls.Catalog;
            public CommandResult Execute(string id,float value=0,float secondaryValue=0)
            {
                CommandResult g=Hub.Guard(this);if(!g.Succeeded)return g;
                try { CommandResult r=Hub._controls.Execute(id,value,secondaryValue);Hub.Refresh();return r; }
                catch(Exception ex){return new CommandResult(CommandStatus.Failed,ex.Message);}
            }
            public CommandResult SetInputContext(RadarInputContext context)
            {
                CommandResult g=Hub.Guard(this);if(!g.Succeeded)return g;
                if(context<RadarInputContext.Normal || context>RadarInputContext.Modal)return new CommandResult(CommandStatus.InvalidArgument,"Invalid input context");
                Context=context;Hub.Refresh();return new CommandResult(CommandStatus.Applied);
            }
            public IRadarPresentation CreatePresentation(string id)
            {
                CommandResult g=Hub.Guard(this);if(!g.Succeeded)throw new InvalidOperationException(g.Reason);
                if(string.IsNullOrWhiteSpace(id)||id.Length>128||Presentations.Count>=4)throw new ArgumentException("Supply a unique presentation ID; at most four per session");
                foreach(Presentation existing in Presentations)if(existing.Id==id)throw new ArgumentException("Duplicate presentation ID");
                var p=new Presentation(this,id);Presentations.Add(p);Hub.Refresh();return p;
            }
            public IDisposable Subscribe(Action<RadarChange> listener)
            {
                CommandResult g=Hub.Guard(this);if(!g.Succeeded)throw new InvalidOperationException(g.Reason);
                if(listener==null)throw new ArgumentNullException(nameof(listener));
                if(_listeners.Count>=8)throw new InvalidOperationException("Subscription limit reached");
                var subscription=new Subscription(this,listener);_listeners.Add(subscription);
                Hub._notifying=true;
                try { subscription.Send(new RadarChange(RadarChangeKind.State|RadarChangeKind.Capabilities|RadarChangeKind.Pages|RadarChangeKind.Display,Hub.Snapshot)); }
                finally {Hub._notifying=false;}
                return subscription;
            }
            internal void Notify(RadarChange change)
            { foreach(Subscription s in _listeners.ToArray())if(!_disposed)s.Send(change); }
            public void Dispose()
            {
                if(_disposed)return;
                if(Thread.CurrentThread.ManagedThreadId!=Hub._thread)throw new InvalidOperationException("Dispose on Unity's main thread");
                _disposed=true;Context=RadarInputContext.Normal;
                foreach(Presentation p in Presentations.ToArray())p.Dispose();
                Hub._sessions.Remove(this);
                bool wasNotifying=Hub._notifying;Hub._notifying=true;
                try
                {
                    var final=new RadarChange(RadarChangeKind.Disconnected|RadarChangeKind.Display,Hub.Snapshot);
                    foreach(Subscription s in _listeners.ToArray())s.Send(final);
                }
                finally {Hub._notifying=wasNotifying;}
                foreach(Subscription s in _listeners.ToArray())s.Dispose();
                // Disconnected is session-local; other consumers must not detach when a peer leaves.
                Hub._pending|=RadarChangeKind.Display;
            }
            private sealed class Subscription : IDisposable
            {
                private Session? _session;
                private readonly Action<RadarChange> _listener;
                internal Subscription(Session session,Action<RadarChange> listener){_session=session;_listener=listener;}
                internal void Send(RadarChange change)
                {
                    Session? owner=_session;if(owner==null)return;
                    try{_listener(change);}catch(Exception ex)
                    {Log.Warn("Integration consumer "+owner._id+" failed; releasing its session: "+ex.Message);owner.Dispose();}
                }
                public void Dispose()
                {
                    if(_session==null)return;
                    if(Thread.CurrentThread.ManagedThreadId!=_session.Hub._thread)throw new InvalidOperationException("Dispose on Unity's main thread");
                    _session._listeners.Remove(this);_session=null;
                }
            }
        }
        internal sealed class Presentation : IRadarPresentation
        {
            internal readonly Session Session;
            internal readonly RadarPageModel Model;
            internal readonly string Id;
            private bool _disposed;
            internal Presentation(Session session,string id){Session=session;Id=id;Model=new RadarPageModel(id);}
            public RadarPageSnapshot Page=>Model.Snapshot;
            internal CommandResult Guard()=>_disposed?new CommandResult(CommandStatus.Disconnected,"Presentation disposed"):Session.Hub.Guard(Session);
            public CommandResult Navigate(string page)
            {
                CommandResult g=Guard();if(!g.Succeeded)return g;
                if(!Model.Navigate(page))return new CommandResult(CommandStatus.Unsupported,"Unknown page");
                Session.Hub.Refresh();return new CommandResult(CommandStatus.Applied);
            }
            public CommandResult ExecuteFunction(string id,long expectedFunctionRevision)
            {
                CommandResult g=Guard();if(!g.Succeeded)return g;
                Session.Hub.Refresh();
                g=Model.Resolve(id,expectedFunctionRevision,out PageFunction? function);
                if(!g.Succeeded || function==null)return g;
                if(function.CommandId==RadarCommands.Navigate)return Navigate(function.Argument);
                return Session.Execute(function.CommandId);
            }
            public CommandResult TryAcquireDisplay(RectTransform container,out IRadarDisplayLease? lease)=>Session.Hub.Acquire(this,container,out lease);
            public void Dispose()
            {
                if(_disposed)return;
                if(Thread.CurrentThread.ManagedThreadId!=Session.Hub._thread)throw new InvalidOperationException("Dispose on Unity's main thread");
                _disposed=true;
                if(Session.Hub._lease?.Presentation==this)Session.Hub.Release(Session.Hub._lease);
                Session.Presentations.Remove(this);
            }
        }
        private sealed class DisplayLease : IRadarDisplayLease
        {
            private readonly RadarIntegration _hub;
            internal readonly Presentation Presentation;
            internal readonly CockpitMfd View;
            private readonly RectTransform _container;
            private readonly int _aircraft;
            internal bool Released,Show;
            private float _readyDeadline=Time.unscaledTime+3f;
            internal RadarDisplayOutput Last;
            internal DisplayLease(RadarIntegration hub,Presentation p,CockpitMfd view,RectTransform container,int aircraft,long generation)
            { _hub=hub;Presentation=p;View=view;_container=container;_aircraft=aircraft;
                Last=new RadarDisplayOutput(generation,"UnityUiMount",new Rect(0,0,1,1),view.PlotBounds,view.OutputSize,0,DisplayStatus.Preparing); }
            public bool IsValid=>!Released && Presentation.Session.IsConnected && _container!=null && View.HasMount;
            public RadarDisplayOutput Output=>Last;
            public CommandResult SetVisible(bool visible)
            {
                CommandResult g=Presentation.Guard();if(!g.Succeeded)return g;
                if(!IsValid)return new CommandResult(CommandStatus.Disconnected,"Display lease is invalid");
                if(visible && !Show)_readyDeadline=Time.unscaledTime+3f;
                Show=visible;View.SetExternalVisible(visible);_hub._pending|=RadarChangeKind.Display;
                return new CommandResult(CommandStatus.Applied);
            }
            internal void Tick()
            {
                if(!IsValid || !NgConfig.Manual.Value || _hub._controls.AircraftGeneration!=_aircraft)
                {_hub.Release(this);return;}
                View.Tick();
                if(View.Failed || !View.HasMount){_hub.Release(this,true);return;}
                DisplayStatus status=!Show || !_container.gameObject.activeInHierarchy || !Config.ShowWindow.Value ? DisplayStatus.Hidden : View.Visible?DisplayStatus.Ready:DisplayStatus.Preparing;
                if(status==DisplayStatus.Ready || status==DisplayStatus.Hidden)_readyDeadline=Time.unscaledTime+3f;
                if(status==DisplayStatus.Preparing && Time.unscaledTime>_readyDeadline){_hub.Release(this,true);return;}
                RadarDisplayOutput next=Last with { Status=status,Size=View.OutputSize,PlotBounds=View.PlotBounds };
                if(next!=Last){Last=next;_hub._pending|=RadarChangeKind.Display;}
            }
            public void Dispose()
            {
                if(Thread.CurrentThread.ManagedThreadId!=_hub._thread)throw new InvalidOperationException("Dispose on Unity's main thread");
                _hub.Release(this);
            }
        }
    }
}
