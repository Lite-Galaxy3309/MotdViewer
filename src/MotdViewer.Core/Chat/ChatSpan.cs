namespace MotdViewer.Core.Chat;

/// <summary>
/// A contiguous run of text that shares one resolved style.
/// </summary>
public readonly record struct ChatSpan(string Text, ChatStyle Style)
{
    public override string ToString() => Text;
}
