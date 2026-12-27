using BOCCHI.Common.Data.SupportJobs;

namespace BOCCHI.Common.Data.OccultCrescent;

public static class PhantomJobStatuses
{
    private static readonly uint[] ByJobIndex =
    [
        4242, 4358, 4359, 4360, 4361, 4362, 4363, 4364, 4365, 4366, 4367, 4368, 4369,
        4803, 4804, 4805,
        5328, 5329, 5330, 5331, 5332, 5333, 5334, 5335
    ];

    public static uint For(SupportJobId id)
    {
        int index = id.Index();
        if ((uint)index >= (uint)ByJobIndex.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, null);
        }

        return ByJobIndex[index];
    }
}
