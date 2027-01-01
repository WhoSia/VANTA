namespace Vanta.Core;

// Beginner one-click plan. Each button maps to the planner candidate with the same
// name, so quick start reuses the existing recommendation rules and adds no new encoding logic.
public sealed record QuickPlan(Plan Plan,double EstimatedBytes,string Summary);

public static class QuickStart
{
    public static readonly IReadOnlyList<string> Tiers=["Quality","Balanced","Compact"];

    // Returns null when the planner has no executable candidate of that tier for this clip.
    public static QuickPlan? Resolve(MediaInfo source,string tier,IReadOnlyCollection<string>? availableCodecs=null)
    {
        if(!Tiers.Contains(tier))throw new ArgumentException("Unknown quick tier.");
        var plan=Planner.Propose(source,availableCodecs).FirstOrDefault(p=>p.Name==tier);
        if(plan is null)return null;
        double bytes=plan.EstimateBytes(source);
        double saved=plan.Savings(source)*100;
        string summary=FormattableString.Invariant($"{plan.Codec} {plan.Height}p · 예상 출력 약 {bytes/1_000_000:0} MB (약 {saved:0}% 절감)");
        return new(plan,bytes,summary);
    }
}
