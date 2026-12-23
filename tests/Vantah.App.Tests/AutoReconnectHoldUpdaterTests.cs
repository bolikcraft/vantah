using Vantah.App.Services;
using Vantah.Core.Update;
using Vantah.Core.Vpn;
using Xunit;
using static Vantah.App.Tests.AutoReconnectTestRig;

namespace Vantah.App.Tests;

public class AutoReconnectHoldUpdaterTests
{
    /// <summary>Дубль обновлялщика: обновление висит, пока тест его не отпустит.</summary>
    private sealed class GatedUpdater : ICliUpdater
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<UpdateResult> UpdateAsync(CancellationToken ct = default)
        {
            Entered.TrySetResult();
            await Release.Task;
            return new UpdateResult(UpdateOutcome.Updated, "");
        }
    }
}
