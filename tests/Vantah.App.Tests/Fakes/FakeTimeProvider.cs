using System;

namespace Vantah.App.Tests.Fakes;

/// <summary>Часы координатора в тестах: время стоит, пока тест его не сдвинет.</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; }
    public override DateTimeOffset GetUtcNow() => Now;
}
