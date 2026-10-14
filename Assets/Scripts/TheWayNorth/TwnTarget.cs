using System;
using UnityEngine;

public enum TwnTargetMode { Origin, Offset, NextFork, AbsoluteIndex }

[Serializable]
public class TwnTarget
{
    public TwnTargetMode Mode = TwnTargetMode.Origin;
    public int Offset;
    public int Index;
    public string SpawnLabel;

    public static TwnTarget Origin() => new TwnTarget { Mode = TwnTargetMode.Origin };
    public static TwnTarget OffsetBy(int offset) => new TwnTarget { Mode = TwnTargetMode.Offset, Offset = offset };
    public static TwnTarget NextFork() => new TwnTarget { Mode = TwnTargetMode.NextFork };
    public static TwnTarget Absolute(int index) => new TwnTarget { Mode = TwnTargetMode.AbsoluteIndex, Index = index };
}
