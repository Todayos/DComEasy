using DComEasy.Core.Common;

namespace DComEasy.Core.Dlls;

public sealed record OpcDllDefinition(
    string FileName,
    string Sha256,
    string ProgId);

public static class OpcDllManifest
{
    public static readonly IReadOnlyList<OpcDllDefinition> Files =
    [
        new(
            "gbda_aut.dll",
            "FBB3C933BAFAAEE858AA064E804A6AB1EF4B6E1D474AFDC2542B571AF2675A5F",
            "Graybox.OPC.DAWrapper"),
        new(
            "OPCDAAuto.dll",
            "57EDB569C1C2330632FB7D370919EB123CEFDB311F369DD7A45A74C1B73F22B0",
            "OPC.Automation")
    ];
}

public enum OpcDllState
{
    Missing,
    Ready,
    NeedsReplacementConfirmation,
    InvalidPayload,
    RegistrationFailed,
    ReadFailed
}

public sealed record OpcDllStatus(
    OpcDllDefinition Definition,
    string SourcePath,
    string TargetPath,
    OpcDllState State,
    bool RegistryValid,
    bool ActivationValid)
{
    public OperationError? CheckError { get; init; }
}

public interface IOpcDllService
{
    Task<OperationResult<IReadOnlyList<OpcDllStatus>>> CheckAsync(
        CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<OpcDllStatus>>> InstallAndRegisterAsync(
        IReadOnlySet<string> confirmedReplacementFileNames,
        CancellationToken cancellationToken, IReadOnlySet<string>? selectedFiles = null);

    Task<OperationResult<bool>> RestoreAsync(
        string backupId,
        CancellationToken cancellationToken);
}
