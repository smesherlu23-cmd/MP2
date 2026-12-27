using MP.Domain;

namespace MP.Application;

public sealed record RunInfo(long Id, string Battle, int Seed, long TimeMs, bool Selected);

public interface IArchive
{
    long Save(RunRecord record);
    RunRecord Get(long id);
    IReadOnlyList<RunInfo> List();
    void Select(long id);
    IReadOnlyList<RunRecord> Selected();
}
