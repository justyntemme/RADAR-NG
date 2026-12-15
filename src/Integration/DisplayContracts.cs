using System;
using System.Collections.Generic;
using UnityEngine;

namespace RDA.Integration
{
    public enum DisplayStatus { Preparing, Ready, Hidden, Released, Failed }
    public sealed record RadarDisplayOutput(long Generation, string Backend, Rect ContentBounds, Rect PlotBounds,
        Vector2 Size, float RotationDegrees, DisplayStatus Status);
    public interface IRadarSession : IDisposable
    {
        bool IsConnected { get; }
        RadarSnapshot Snapshot { get; }
        IReadOnlyList<CommandSpec> Commands { get; }
        CommandResult Execute(string commandId, float value = 0, float secondaryValue = 0);
        IDisposable Subscribe(Action<RadarChange> listener);
        IRadarPresentation CreatePresentation(string presentationId);
        CommandResult SetInputContext(RadarInputContext context);
    }
    public interface IRadarPresentation : IDisposable
    {
        RadarPageSnapshot Page { get; }
        CommandResult Navigate(string pageId);
        CommandResult ExecuteFunction(string functionId, long expectedFunctionRevision);
        CommandResult TryAcquireDisplay(RectTransform contentContainer, out IRadarDisplayLease? lease);
    }
    public interface IRadarDisplayLease : IDisposable
    {
        bool IsValid { get; }
        RadarDisplayOutput Output { get; }
        CommandResult SetVisible(bool visible);
    }
    // RADAR-owned entrypoint; there is no assembly or plugin reference to any consumer.
    public static class RadarApi
    {
        public const int MajorVersion = 1, MinorVersion = 1;
        internal static RadarIntegration? Provider;
        public static bool TryConnect(int apiMajor, int minimumMinor, Behaviour owner, string consumerId,
            out IRadarSession? session, out string reason)
        {
            session=null;
            if (apiMajor != MajorVersion || minimumMinor < 0 || minimumMinor > MinorVersion)
            { reason="Unsupported RADAR integration API version"; return false; }
            if (Provider == null) { reason="RADAR is not ready"; return false; }
            return Provider.Connect(owner, consumerId, out session, out reason);
        }
    }
}
