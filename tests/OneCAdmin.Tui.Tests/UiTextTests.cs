using OneCAdmin.Tui.Ui;
using Xunit;

namespace OneCAdmin.Tui.Tests;

public class UiTextTests
{
    [Fact]
    public void IsVersionMismatch_DetectsRasError()
    {
        // настоящий текст ошибки ras при несовпадении версии ras и кластера
        Assert.True(UiText.IsVersionMismatch(
            "rac завершился с кодом 1: Различаются версии клиента и сервера (8.3.27.1936 - 8.3.17.1549)"));
    }

    [Theory]
    [InlineData("Ошибка соединения с сервером агентирования")]
    [InlineData("")]
    [InlineData("Connection refused")]
    public void IsVersionMismatch_OtherErrorsAreNotMismatch(string message)
    {
        Assert.False(UiText.IsVersionMismatch(message));
    }
}
