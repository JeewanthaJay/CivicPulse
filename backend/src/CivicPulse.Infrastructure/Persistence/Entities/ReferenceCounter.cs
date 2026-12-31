namespace CivicPulse.Infrastructure.Persistence.Entities;

/// <summary>
/// Infrastructure-only counter table used to hand out sequential, human-readable issue reference numbers
/// (CP-YYYY-NNNNNN) atomically per calendar year.
/// </summary>
internal sealed class ReferenceCounter
{
    public int Year { get; set; }
    public int LastValue { get; set; }
}
