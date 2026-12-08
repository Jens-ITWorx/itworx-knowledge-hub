namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>An immutable, chronological project update. Corrections append a new
/// update that supersedes an earlier one; history is never rewritten
/// (docs/15-project-hub.md).</summary>
public sealed class ProjectUpdate
{
    private ProjectUpdate(
        Guid id,
        Guid projectId,
        ProjectUpdateCategory category,
        string title,
        string summaryMarkdown,
        ProjectUpdateVerificationStatus verificationStatus,
        Guid actorId,
        DateTimeOffset occurredAt,
        string? commitSha,
        string? releaseTag,
        string? issueIdentifier,
        string? url,
        Guid? pageId,
        Guid? decisionRecordId,
        Guid? milestoneId,
        Guid? attachmentReferenceId,
        Guid? supersedesUpdateId,
        DateTimeOffset createdAt)
    {
        Id = id;
        ProjectId = projectId;
        Category = category;
        Title = title;
        SummaryMarkdown = summaryMarkdown;
        VerificationStatus = verificationStatus;
        ActorId = actorId;
        OccurredAt = occurredAt;
        CommitSha = commitSha;
        ReleaseTag = releaseTag;
        IssueIdentifier = issueIdentifier;
        Url = url;
        PageId = pageId;
        DecisionRecordId = decisionRecordId;
        MilestoneId = milestoneId;
        AttachmentReferenceId = attachmentReferenceId;
        SupersedesUpdateId = supersedesUpdateId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    public ProjectUpdateCategory Category { get; }

    public string Title { get; }

    public string SummaryMarkdown { get; }

    public ProjectUpdateVerificationStatus VerificationStatus { get; private set; }

    public Guid ActorId { get; }

    public DateTimeOffset OccurredAt { get; }

    public string? CommitSha { get; }

    public string? ReleaseTag { get; }

    public string? IssueIdentifier { get; }

    public string? Url { get; }

    public Guid? PageId { get; }

    public Guid? DecisionRecordId { get; }

    public Guid? MilestoneId { get; }

    public Guid? AttachmentReferenceId { get; }

    /// <summary>Set when this update is itself a correction that supersedes an earlier
    /// one — the earlier update's <see cref="VerificationStatus"/> is separately marked
    /// <see cref="ProjectUpdateVerificationStatus.Superseded"/>, never deleted.</summary>
    public Guid? SupersedesUpdateId { get; }

    public DateTimeOffset CreatedAt { get; }

    public const int MaxTitleLength = 200;

    public static ProjectUpdate Create(
        Guid projectId,
        ProjectUpdateCategory category,
        string title,
        string summaryMarkdown,
        ProjectUpdateVerificationStatus verificationStatus,
        Guid actorId,
        DateTimeOffset occurredAt,
        string? commitSha,
        string? releaseTag,
        string? issueIdentifier,
        string? url,
        Guid? pageId,
        Guid? decisionRecordId,
        Guid? milestoneId,
        Guid? attachmentReferenceId,
        Guid? supersedesUpdateId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var trimmedTitle = title.Trim();
        if (trimmedTitle.Length > MaxTitleLength)
        {
            trimmedTitle = trimmedTitle[..MaxTitleLength];
        }

        return new ProjectUpdate(
            Guid.NewGuid(),
            projectId,
            category,
            trimmedTitle,
            summaryMarkdown?.Trim() ?? string.Empty,
            verificationStatus,
            actorId,
            occurredAt,
            NullIfBlank(commitSha),
            NullIfBlank(releaseTag),
            NullIfBlank(issueIdentifier),
            NullIfBlank(url),
            pageId,
            decisionRecordId,
            milestoneId,
            attachmentReferenceId,
            supersedesUpdateId,
            now);
    }

    /// <summary>Marks this update as superseded by a newer correction — the correction
    /// itself is a brand-new <see cref="ProjectUpdate"/> row with
    /// <see cref="SupersedesUpdateId"/> pointing back here; this method never mutates the
    /// substantive fields of the original.</summary>
    public void MarkSuperseded()
    {
        VerificationStatus = ProjectUpdateVerificationStatus.Superseded;
    }

    public void MarkVerified()
    {
        if (VerificationStatus == ProjectUpdateVerificationStatus.Superseded)
        {
            throw new InvalidOperationException("A superseded update cannot be re-verified; create a correction instead.");
        }

        VerificationStatus = ProjectUpdateVerificationStatus.Verified;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
