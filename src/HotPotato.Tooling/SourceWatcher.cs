using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace HotPotato.Tooling;

public static class SourceWatcher
{
	public static async IAsyncEnumerable<string> Watch(string file,
		TimeSpan debounce,
		[EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		var path = Path.GetFullPath(file);
		var changes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
		{
			FullMode = BoundedChannelFullMode.DropWrite,
			SingleReader = true,
		});
		using var watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
		{
			NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
		};
		watcher.Changed += (_, _) => changes.Writer.TryWrite(true);
		watcher.Created += (_, _) => changes.Writer.TryWrite(true);
		watcher.Renamed += (_, _) => changes.Writer.TryWrite(true);
		watcher.Deleted += (_, _) => changes.Writer.TryWrite(true);
		watcher.Error += (_, _) => changes.Writer.TryWrite(true);
		watcher.EnableRaisingEvents = true;

		var initial = true;
		string? previous = null;

		while (!cancellationToken.IsCancellationRequested)
		{
			if (!initial)
			{
				_ = await changes.Reader.ReadAsync(cancellationToken);

				do
				{
					await Task.Delay(debounce, cancellationToken);
				} while (changes.Reader.TryRead(out _));
			}

			initial = false;
			string? source = null;

			try
			{
				source = await File.ReadAllTextAsync(path, cancellationToken);
			}
			catch (IOException)
			{
				// Editors may briefly replace or lock the file during an atomic save.
				await Task.Delay(debounce, cancellationToken);
				_ = changes.Writer.TryWrite(true);
			}

			if (source is null || source == previous)
				continue;

			previous = source;

			yield return source;
		}
	}
}
