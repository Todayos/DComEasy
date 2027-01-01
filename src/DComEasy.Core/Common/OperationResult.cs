using DComEasy.Core.Localization;
using System.Text.Json.Serialization;

namespace DComEasy.Core.Common;

public enum ErrorConfidence
{
    Confirmed,
    Probable
}

[method: JsonConstructor]
public sealed record OperationError(
    string Stage,
    string Code,
    string Message,
    ErrorConfidence Confidence,
    string? Suggestion = null)
{
    public LocalizedText? MessageText { get; init; }
    public LocalizedText? SuggestionText { get; init; }

    public OperationError(string Stage, string Code, object Message, ErrorConfidence Confidence, object? Suggestion = null)
        : this(Stage, Code, BackendText.Legacy(Message), Confidence, Suggestion is null ? null : BackendText.Legacy(Suggestion))
    {
        MessageText = BackendText.AsText(Message);
        SuggestionText = Suggestion is null ? null : BackendText.AsText(Suggestion);
    }
}

public sealed record OperationResult<T>
{
    public bool IsSuccess { get; init; }

    public T? Value { get; init; }

    public OperationError? Error { get; init; }

    public static OperationResult<T> Success(T value) => new()
    {
        IsSuccess = true,
        Value = value
    };

    public static OperationResult<T> Failure(OperationError error) => new()
    {
        IsSuccess = false,
        Error = error
    };
}
