using Vantah.App.Localization;
using Xunit;

namespace Vantah.App.Tests.Localization;

public class KillSwitchReconnectKeysTests
{
    [Theory]
    [InlineData("en", "The tunnel has stopped. Kill switch will reconnect it.")]
    [InlineData("ru", "Туннель остановился. Kill switch переподключит его сам.")]
    public void Reconnect_line_is_verbatim_in_english_and_russian(string lang, string expected)
    {
        var loc = new Localizer();
        loc.SetLanguage(lang);
        Assert.Equal(expected, loc[LocKeys.Status_KillSwitchReconnecting]);
    }

    [Theory]
    [InlineData("en",
        "If the VPN drops, the connection reconnects automatically (--boot flag). "
        + "If the CLI process itself stops, Vantah reconnects too. "
        + "This does not block traffic: a brief leak is possible between the drop and reconnection. "
        + "Applies on the next connection.")]
    [InlineData("ru",
        "При обрыве связи VPN переподключается автоматически (флаг --boot). "
        + "Если процесс CLI остановился, Vantah подключит туннель сам. "
        + "Это не блокировка трафика: между обрывом и переподключением возможна кратковременная утечка. "
        + "Настройка применяется при следующем подключении.")]
    public void Help_is_verbatim_in_english_and_russian(string lang, string expected)
    {
        var loc = new Localizer();
        loc.SetLanguage(lang);
        Assert.Equal(expected, loc[LocKeys.Settings_KillSwitchHelp]);
    }

    [Theory]
    [InlineData("de", "Wenn der CLI-Prozess selbst stoppt, verbindet Vantah ebenfalls neu.")]
    [InlineData("fr", "Si le processus CLI s'arrête lui-même, Vantah se reconnecte aussi.")]
    [InlineData("es", "Si el proceso de la CLI se detiene por sí solo, Vantah también se reconecta.")]
    [InlineData("it", "Se il processo CLI si arresta da solo, Vantah si riconnette comunque.")]
    [InlineData("pl", "Jeśli proces CLI sam się zatrzyma, Vantah również połączy się ponownie.")]
    [InlineData("uk", "Якщо процес CLI зупинився сам, Vantah також перепідключиться.")]
    [InlineData("tr", "CLI işlemi kendiliğinden durursa Vantah yeniden bağlanır.")]
    [InlineData("pt-BR", "Se o próprio processo da CLI parar, o Vantah também reconecta.")]
    [InlineData("zh-Hans", "如果 CLI 进程本身停止，Vantah 也会自动重新连接。")]
    [InlineData("id", "Jika proses CLI itu sendiri berhenti, Vantah juga menyambung ulang.")]
    public void Help_names_the_cli_stop_in_every_other_language(string lang, string sentence)
    {
        var loc = new Localizer();
        loc.SetLanguage(lang);
        Assert.Contains(sentence, loc[LocKeys.Settings_KillSwitchHelp]);
    }
}
