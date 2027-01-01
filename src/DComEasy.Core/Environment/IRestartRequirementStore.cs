namespace DComEasy.Core.Environment;

public interface IRestartRequirementStore
{
    bool IsRestartRequired();
    void MarkRequired();
}
