using System;
using System.Threading;
using System.Threading.Tasks;
using Vantah.Core.Update;

namespace Vantah.App.Services;

public sealed class AutoReconnectHoldUpdater(ICliUpdater inner, VpnCoordinator coordinator) : ICliUpdater
{
    // Во время обновления демон CLI перезапускается, поэтому новых попыток переподключения
    // быть не должно, а летящую попытку нужно дождаться.
    public async Task<UpdateResult> UpdateAsync(CancellationToken ct = default)
    {
        using var hold = coordinator.HoldAutoReconnect();
        await coordinator.WaitUntilIdleAsync(ct);
        return await inner.UpdateAsync(ct);
    }
}
