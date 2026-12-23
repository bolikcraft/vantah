using Vantah.App.Platform;
using Xunit;

public class BackendPreferenceTests
{
    private static WindowingBackend Read(string? value, bool waylandAvailable = true) =>
        BackendPreference.Read(
            name => name == BackendPreference.EnvName ? value : null,
            waylandAvailable);

    [Fact]
    public void Wayland_by_default_when_the_session_has_it()
    {
        Assert.Equal(WindowingBackend.Wayland, Read(null));
    }

    [Fact]
    public void X11_by_default_in_an_X11_session()
    {
        Assert.Equal(WindowingBackend.X11, Read(null, waylandAvailable: false));
    }

    [Fact]
    public void X11_explicitly_wins_over_a_Wayland_session()
    {
        Assert.Equal(WindowingBackend.X11, Read("x11"));
    }

    // Явная просьба о Wayland в X11-сессии не должна менять бэкенд: UseWaylandWithFallback
    // сам откатится на X11.
    [Fact]
    public void Wayland_explicit_is_kept_without_a_Wayland_session()
    {
        Assert.Equal(WindowingBackend.Wayland, Read("wayland", waylandAvailable: false));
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

    // Опечатка в переменной не должна ронить запуск: её правят вслепую, из автозапуска,
    // где сообщение об ошибке никто не увидит.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("waylnd")]
    [InlineData("xorg")]
    public void Unknown_values_fall_back_to_the_default(string value)
    {
        Assert.Equal(WindowingBackend.Wayland, Read(value));
        Assert.Equal(WindowingBackend.X11, Read(value, waylandAvailable: false));
    }

    [Theory]
    [InlineData("wayland-0", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Wayland_is_available_when_WAYLAND_DISPLAY_is_set(string? display, bool expected)
    {
        Assert.Equal(
            expected,
            BackendPreference.IsWaylandAvailable(name => name == "WAYLAND_DISPLAY" ? display : null));
    }
}
