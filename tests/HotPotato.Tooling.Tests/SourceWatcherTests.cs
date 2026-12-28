using HotPotato.Tooling;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class SourceWatcherTests
{
	[Test]
	public async Task WatchesInitialContentAndAtomicReplacements()
	{
		var directory = Directory.CreateTempSubdirectory("hotpotato-watch-");
		var file = Path.Combine(directory.FullName, "Program.hp");
		using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

		try
		{
			await File.WriteAllTextAsync(file, "first", cancellation.Token);
			await using var changes = SourceWatcher.Watch(file, TimeSpan.FromMilliseconds(30), cancellation.Token)
				.GetAsyncEnumerator(cancellation.Token);
			Assert.That(await changes.MoveNextAsync(), Is.True);
			Assert.That(changes.Current, Is.EqualTo("first"));

			await File.WriteAllTextAsync(file, "second", cancellation.Token);
			Assert.That(await changes.MoveNextAsync(), Is.True);
			Assert.That(changes.Current, Is.EqualTo("second"));

			var replacement = Path.Combine(directory.FullName, "replacement");
			await File.WriteAllTextAsync(replacement, "third", cancellation.Token);
			File.Move(replacement, file, overwrite: true);
			Assert.That(await changes.MoveNextAsync(), Is.True);
			Assert.That(changes.Current, Is.EqualTo("third"));
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}
}
