using System.Numerics;

namespace BOCCHI.Common.Services;

public interface IActivityNavigation
{
    bool CanPathfind { get; }

    bool IsBusy { get; }

    void Cancel();

    void PathTo(Vector3 destination, string name, string id);

    void PathToPoint(Vector3 destination, string name, string id);
}
