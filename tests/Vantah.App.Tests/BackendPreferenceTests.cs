using Vantah.App.Platform;
using Xunit;

public class BackendPreferenceTests
{
    private static WindowingBackend Read(string? value) =>
        BackendPreference.Read(name => name == BackendPreference.EnvName ? value : null);

    // Умолчание — X11, пока Avalonia не научится сообщать app_id на Wayland.
    [Fact]
    public void X11_when_the_variable_is_not_set()
    {
        Assert.Equal(WindowingBackend.X11, Read(null));
    }

    [Theory]
    [InlineData("wayland")]
    [InlineData("Wayland")]
    [InlineData("  WAYLAND  ")]
    public void Wayland_is_case_and_space_insensitive(string value)
    {
        Assert.Equal(WindowingBackend.Wayland, Read(value));
    }

    [Theory]
    [InlineData("x11")]
    [InlineData("X11")]
    [InlineData(" x11 ")]
    public void X11_can_be_requested_explicitly(string value)
    {
        Assert.Equal(WindowingBackend.X11, Read(value));
    }

    // Опечатка в переменной не должна ронять запуск: её правят вслепую, из автозапуска,
    // где сообщение об ошибке никто не увидит.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("waylnd")]
    [InlineData("xorg")]
    public void Unknown_values_fall_back_to_the_default(string value)
    {
        Assert.Equal(WindowingBackend.X11, Read(value));
    }
}
