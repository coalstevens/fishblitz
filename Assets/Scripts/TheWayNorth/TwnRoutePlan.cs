using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Concrete, saved locations. IDs are independent of scene assets and exploration order.</summary>
public class TwnRoutePlan
{
    public class Location
    {
        public string Id;
        public string SceneName;
        public int Position;
        public string Next;
    }

    public List<Location> Locations = new();
    public Location Find(string id) => Locations.Find(n => n.Id == id);

    public static TwnRoutePlan Resolve(TwnConfig config, System.Random random)
    {
        string[] errors = config.Validate().ToArray();
        if (errors.Length > 0) throw new InvalidOperationException(string.Join("\n", errors));
        var plan = new TwnRoutePlan();
        plan.Add("sawmill", config.StartScene, 0);
        plan.AddSection("canyon", config.Opening, random, 1, "canyon.fork");
        plan.Find("sawmill").Next = "canyon.1";
        int forkPosition = plan.Locations.Count;
        plan.Add("canyon.fork", config.ForkScene, forkPosition);
        foreach (var branch in config.Branches)
            plan.AddSection(branch.Id, branch.Path, random, forkPosition + 1, "loggers-rest");
        int mergePosition = plan.Locations.Max(n => n.Position) + 1;
        plan.Add("loggers-rest", config.MergeScene, mergePosition);
        return plan;
    }

    private void Add(string id, SceneReference scene, int position) => Locations.Add(new Location
    {
        Id = id, SceneName = scene.SceneName, Position = position
    });

    private void AddSection(string prefix, TwnRouteSection section, System.Random random, int position, string next)
    {
        var scenes = section.Resolve(random);
        for (int i = 0; i < scenes.Count; i++)
        {
            string id = $"{prefix}.{i + 1}";
            Add(id, scenes[i], position + i);
            Find(id).Next = i + 1 < scenes.Count ? $"{prefix}.{i + 2}" : next;
        }
    }

    public bool IsValid() => Locations != null && Locations.Count > 0
        && Locations.All(n => n != null && !string.IsNullOrEmpty(n.Id) && !string.IsNullOrEmpty(n.SceneName))
        && Locations.Select(n => n.Id).Distinct().Count() == Locations.Count
        && new[] { "sawmill", "canyon.1", "canyon.fork", "loggers-rest" }.All(id => Find(id) != null)
        && Locations.All(n => string.IsNullOrEmpty(n.Next) || Find(n.Next) != null);
}
