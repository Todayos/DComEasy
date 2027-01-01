using DComEasy.Core.Common;

namespace DComEasy.Core.Users;

public interface IOpcCredentialStore
{
    OperationResult<LocalCredential?> Read();

    OperationResult<bool> Save(LocalCredential credential);

    OperationResult<bool> Delete();
}
