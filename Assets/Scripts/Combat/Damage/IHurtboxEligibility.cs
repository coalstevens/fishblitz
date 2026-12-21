/// <summary>Optional owner-level hit gate, independent of solid-body collision layers.</summary>
public interface IHurtboxEligibility
{
    bool CanReceiveHits { get; }
}
