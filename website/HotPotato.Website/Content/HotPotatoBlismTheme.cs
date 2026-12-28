using Blism.Blazor;
using Blism.Core;

namespace HotPotato.Website.Content;

internal sealed class HotPotatoBlismTheme : ITheme, ITokenStyleRenderer
{
	private readonly Dictionary<StyleTokenType, TokenStyle> styles =
		Enum.GetValues<StyleTokenType>().ToDictionary(type => type, _ => new TokenStyle());
	private readonly TokenStyle defaultStyle = new();

	public TokenStyle GetDefaultStyle() => defaultStyle;

	public TokenStyle? GetTokenStyle(StyleTokenType tokenType) => styles.GetValueOrDefault(tokenType);

	// CSS resolves the same palette in light and dark modes, including after a theme switch.
	public string Render(TokenStyle? style)
	{
		foreach (var (type, value) in styles)
		{
			if (!ReferenceEquals(value, style))
				continue;

			return type switch
			{
				StyleTokenType.Keyword => "color:var(--token-keyword)",
				StyleTokenType.Number => "color:var(--token-number)",
				StyleTokenType.String => "color:var(--token-string)",
				StyleTokenType.Comment or StyleTokenType.Punctuation => "color:var(--muted)",
				_ => "",
			};
		}

		return "";
	}
}
