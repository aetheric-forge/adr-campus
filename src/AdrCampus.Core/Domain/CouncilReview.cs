namespace AdrCampus.Core.Domain;

public enum Position { For, Against, Abstain }
public sealed record Contribution(Guid Principal, DateTimeOffset At, string Reason, Position? Vote);
public sealed record Withdrawal(Guid By, DateTimeOffset At, string Reason);

/// One immutable electorate and proposal snapshot per ADR. DeciderId identifies the council.
public sealed record CouncilReview(AdrProposal Adr, Guid Source, Guid Council, string Mandate,
    string Policy, Dictionary<Guid, Guid> Appointments, Contribution[] Discussion, Withdrawal? Withdrawal = null)
{
    public const string Majority = "All eligible members vote. For > Against accepts, For < Against rejects, equality deadlocks. Abstentions count only toward quorum.";
    public bool Open => Adr.FinalDecision is null && Withdrawal is null;

    public bool Eligible(Guid principal, Guid appointment) =>
        Open && Appointments.TryGetValue(principal, out var id) && id == appointment;

    public bool HasVoted(Guid principal) => Discussion.Any(c => c.Principal == principal && c.Vote.HasValue);

    public CouncilReview Participate(Guid appointment, Contribution input)
    {
        if (!Eligible(input.Principal, appointment)) throw new UnauthorizedAccessException();
        if (Policy != Majority || input.Reason.Length > 4000 ||
            (input.Vote is null ? string.IsNullOrWhiteSpace(input.Reason)
                : !Enum.IsDefined(input.Vote.Value) || HasVoted(input.Principal)))
            throw new InvalidOperationException("Invalid contribution or duplicate ballot.");

        var next = this with { Discussion = [..Discussion, input] };
        var ballots = next.Discussion.Where(c => c.Vote.HasValue).ToArray();
        if (ballots.Length != Appointments.Count) return next;

        var yes = ballots.Count(c => c.Vote == Position.For);
        var no = ballots.Count(c => c.Vote == Position.Against);
        var result = yes > no ? DecisionOutcome.Accepted :
            yes < no ? DecisionOutcome.Rejected : DecisionOutcome.Deadlocked;
        var note = $"For {yes}, against {no}, abstained {ballots.Length - yes - no}. See recorded deliberation.";
        return next with { Adr = Adr.Decide(result, new MemberId(Council.ToString()), note, input.At) };
    }
}
