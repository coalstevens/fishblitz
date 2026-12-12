using System;
using UnityEngine;

public enum TwnTargetMode { Origin, Offset, NextFork, AbsoluteIndex, LocationId }

[Serializable]
public class TwnTarget
{
    public TwnTargetMode Mode = TwnTargetMode.Origin;
    public int Offset;
    public int Index;
    public string LocationId = "sawmill";
    public string SpawnLabel;

    public static TwnTarget Location(string id) => new TwnTarget { Mode = TwnTargetMode.LocationId, LocationId = id };
    public static TwnTarget Origin() => new TwnTarget { Mode = TwnTargetMode.Origin };
    public static TwnTarget OffsetBy(int offset) => new TwnTarget { Mode = TwnTargetMode.Offset, Offset = offset };
    public static TwnTarget NextFork() => new TwnTarget { Mode = TwnTargetMode.NextFork };
    public static TwnTarget Absolute(int index) => new TwnTarget { Mode = TwnTargetMode.AbsoluteIndex, Index = index };
}
