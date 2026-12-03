namespace Vispl.HRManagement.UI.Components.Hr.Shared;

public sealed record HrValidationIssue(
    string SectionKey,
    string SectionLabel,
    string SubGroup,
    string FieldLabel,
    string Message,
    bool IsWarning = false);
