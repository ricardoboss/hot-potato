using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace HotPotato.Projects;

public sealed class ProjectWatcher : IDisposable
{
	private readonly Channel<bool> changes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
	{
		FullMode = BoundedChannelFullMode.DropWrite,
		SingleReader = true,
	});
	private readonly Dictionary<string, FileSystemWatcher> watchers =
		new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

	public ProjectWatcher(string path)
	{
		var directory = Directory.Exists(path)
			? Path.GetFullPath(path)
			: Path.GetDirectoryName(Path.GetFullPath(path))!;
		Add(directory);
	}

	public void Update(ProjectGraph graph)
	{
		var directories = graph.Projects.Where(project => !project.Cached)
			.Select(project => project.Manifest.Directory)
			.ToHashSet(watchers.Comparer);
		foreach (var directory in directories)
			Add(directory);

		foreach (var directory in watchers.Keys.Where(directory => !directories.Contains(directory)).ToArray())
		{
			watchers[directory].Dispose();
			watchers.Remove(directory);
		}
	}

	private void Add(string directory)
	{
		if (watchers.ContainsKey(directory))
			return;
		var watcher = new FileSystemWatcher(directory)
		{
			IncludeSubdirectories = true,
			NotifyFilter = NotifyFilters.FileName |
			               NotifyFilters.DirectoryName |
			               NotifyFilters.LastWrite |
			               NotifyFilters.Size,
		};
		watcher.Changed += (_, args) => Changed(args.FullPath);
		watcher.Created += (_, args) => Changed(args.FullPath);
		watcher.Deleted += (_, args) => Changed(args.FullPath);
		watcher.Renamed += (_, args) =>
		{
			Changed(args.OldFullPath);
			Changed(args.FullPath);
		};
		watcher.Error += (_, _) => changes.Writer.TryWrite(true);
		watchers.Add(directory, watcher);
		watcher.EnableRaisingEvents = true;

		void Changed(string path)
		{
			var relative = Path.GetRelativePath(directory, path);

			if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			    .Any(part => part is "build" or ".git"))
				return;

			var name = Path.GetFileName(path);
			if (Path.GetExtension(path) == ".hp" ||
			    name is ProjectManifest.FileName or ProjectManifest.OverrideFileName or ProjectManifest.LockFileName ||
			    Path.GetExtension(path).Length == 0)
				changes.Writer.TryWrite(true);
		}
	}

	public async IAsyncEnumerable<bool> Watch(TimeSpan debounce,
		[EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		yield return true;

		while (!cancellationToken.IsCancellationRequested)
		{
			_ = await changes.Reader.ReadAsync(cancellationToken);

			do
			{
				await Task.Delay(debounce, cancellationToken);
			} while (changes.Reader.TryRead(out _));

			yield return true;
		}
	}

	public void Dispose()
	{
		foreach (var watcher in watchers.Values)
			watcher.Dispose();
	}
}
