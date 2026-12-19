using Microsoft.UI.Xaml.Controls;
using MotdViewer.Core.Chat;

namespace MotdViewer.Pages;

public sealed partial class ReferencePage : Page
{
    private static readonly string[] ColorNames =
    [
        "0 black", "1 dark_blue", "2 dark_green", "3 dark_aqua",
        "4 dark_red", "5 dark_purple", "6 gold", "7 gray",
        "8 dark_gray", "9 blue", "a green", "b aqua",
        "c red", "d light_purple", "e yellow", "f white",
    ];

    public ReferencePage()
    {
        InitializeComponent();
        Loaded += (_, _) => Populate();
    }

    private void Populate()
    {
        var colors = new[]
        {
            Color0, Color1, Color2, Color3, Color4, Color5, Color6, Color7,
            Color8, Color9, Color10, Color11, Color12, Color13, Color14, Color15,
        };

        for (var i = 0; i < colors.Length; i++)
        {
            var code = "0123456789abcdef"[i];
            colors[i].SetLegacyText($"§{code}{ColorNames[i]}   样例文字");
        }

        FormatDisplay.SetLegacyText(
            "§l§f粗体§r   §o斜体§r   §n下划线§r   §m删除线§r   §k混淆文字§r\n" +
            "§c§l组合格式：红色粗体§r   §e§o§n黄色斜体下划线§r");

        HexDisplay.SetLegacyText(
            "§x§f§f§5§5§f§fHex 粉色 (BungeeCord)   §#55FF55Hex 绿色   &#FFAA00Hex 橙色\n" +
            "§x§2§0§8§0§F§F渐变起点 → §x§F§F§2§0§8§0渐变终点");

        JsonDisplay.SetText(JsonChatParser.Parse(
            """{"text":"A ","color":"gold","bold":true,"extra":[{"text":"Line 1","color":"#55FF55"},{"text":"\n"},{"text":"Line 2","italic":true},{"text":" §kSecret"}]}"""));

        JsonSampleText.Text =
            """{ "text": "A ", "color": "gold", "bold": true, "extra": [ { "text": "Line 1", "color": "#55FF55" }, { "text": "\n" }, { "text": "Line 2", "italic": true } ] }""";
    }

    private void PreviewBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = PreviewBox.Text;
        if (string.IsNullOrEmpty(text))
        {
            text = "§6Gold §lBold§r §aGreen §x§f§f§5§5§f§fHex §kObfuscated";
        }

        PreviewDisplay.AnimateObfuscation = true;
        PreviewDisplay.SetLegacyText(text);
    }
}
