using System.Security.Cryptography;
using System.Text.Json;
using HotPotato.Compiler.Ir;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Caching;

public sealed class CompilationCache(string? directory = null)
{
	private const int DigestLength = 32;
	private readonly Dictionary<string, ParsedSource> syntax = new(StringComparer.Ordinal);
	private readonly Dictionary<string, (byte[] Key, IrFunction[] Functions)> memory = new(StringComparer.Ordinal);

	public int ParsedFiles { get; private set; }

	public int ReusedFiles { get; private set; }

	public int LoweredFiles { get; private set; }

	internal ParsedSource Parse(ProjectSource source, HotPotatoParserService parser)
	{
		var identity = CompilationCacheKeys.Identity(source);

		if (syntax.TryGetValue(identity, out var previous) && previous.Source.Text == source.Source.Text)
			return previous;

		ParsedFiles++;
		var parsed = ParsedSource.From(parser.Parse(source.Source.Text, source.Source.Path));
		syntax[identity] = parsed;

		return parsed;
	}

	internal void Prepare(IReadOnlyList<ProjectSource> sources)
	{
		var current = sources.Select(CompilationCacheKeys.Identity).ToHashSet(StringComparer.Ordinal);
		foreach (var identity in syntax.Keys.Where(identity => !current.Contains(identity)).ToArray())
			_ = syntax.Remove(identity);
		foreach (var identity in memory.Keys.Where(identity => !current.Contains(identity)).ToArray())
			_ = memory.Remove(identity);
	}

	internal IrFunction[]? Read(
		string identity,
		byte[] key,
		IReadOnlyList<string> functionNames,
		Func<IrFunction[], bool>? canReuse = null)
	{
		var functions = memory.TryGetValue(identity, out var previous) && previous.Key.SequenceEqual(key)
			? previous.Functions
			: ReadArtifact(identity, key);

		if (functions is not null && functions.Select(function => function.Name).SequenceEqual(functionNames) &&
		    (canReuse?.Invoke(functions) ?? true))
		{
			memory[identity] = (key, functions);
			ReusedFiles++;

			return functions;
		}

		LoweredFiles++;

		return null;
	}

	private IrFunction[]? ReadArtifact(string identity, byte[] key)
	{
		if (directory is null)
			return null;

		try
		{
			var path = ArtifactPath(identity);

			if (!File.Exists(path))
				return null;

			var bytes = File.ReadAllBytes(path);

			if (bytes.Length <= DigestLength * 2 || !bytes.AsSpan(0, DigestLength).SequenceEqual(key))
				return null;

			var payload = bytes.AsSpan(DigestLength * 2);

			if (!bytes.AsSpan(DigestLength, DigestLength).SequenceEqual(SHA256.HashData(payload)))
				return null;

			return JsonSerializer.Deserialize(payload, CacheJsonContext.Default.IrFunctionArray);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	internal void Write(string identity, byte[] key, IrFunction[] functions)
	{
		memory[identity] = (key, functions);

		if (directory is null)
			return;

		var target = ArtifactPath(identity);
		var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";

		try
		{
			var payload = JsonSerializer.SerializeToUtf8Bytes(functions, CacheJsonContext.Default.IrFunctionArray);
			Directory.CreateDirectory(directory);

			using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				stream.Write(key);
				stream.Write(SHA256.HashData(payload));
				stream.Write(payload);
			}

			File.Move(temporary, target, overwrite: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A cache is disposable; a missing or unwritable cache must not prevent compilation.
		}
		finally
		{
			try
			{
				File.Delete(temporary);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private string ArtifactPath(string identity) => Path.Combine(directory!, identity + ".hpic");
}
