namespace HotPotato.Syntax.Ast;

public static class AstKindNames
{
	extension(AstKind kind)
	{
		public string DisplayName()
		{
			var name = kind.ToString();

			return char.ToLowerInvariant(name[0]) + name[1..];
		}
	}
}
