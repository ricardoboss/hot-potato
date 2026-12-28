using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace HotPotato.Projects;

internal sealed class GitDependencyCache(string cacheRoot)
{
	public string Resolve(string repository, string reference, string? commit, out string resolvedCommit)
	{
		var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(repository))).ToLowerInvariant();
		var root = Path.Combine(cacheRoot, key);
		if (commit is not null && Directory.Exists(Path.Combine(root, commit)))
		{
			resolvedCommit = commit;
			return Path.Combine(root, commit);
		}

		Directory.CreateDirectory(root);
		using var mutex = new Mutex(false, $"HotPotato.Git.{key}");
		try
		{
			try { _ = mutex.WaitOne(); }
			catch (AbandonedMutexException) { }

			var mirror = Path.Combine(root, "repository.git");
			if (!Directory.Exists(mirror))
				Run(root, "init", "--bare", mirror);

			Run(mirror, "fetch", "--no-tags", "--", repository, commit ?? reference);
			resolvedCommit = Run(mirror, "rev-parse", "FETCH_HEAD^{commit}").Trim();
			if (commit is not null && !string.Equals(commit, resolvedCommit, StringComparison.Ordinal))
				throw new ProjectException($"Git dependency {repository} did not resolve to locked commit {commit}.");

			var destination = Path.Combine(root, resolvedCommit);
			if (Directory.Exists(destination))
				return destination;

			var staging = Path.Combine(root, $".restore-{Guid.NewGuid():N}");
			var archive = staging + ".zip";
			try
			{
				Run(mirror, "archive", "--format=zip", $"--output={archive}", resolvedCommit);
				ZipFile.ExtractToDirectory(archive, staging);
				Directory.Move(staging, destination);
			}
			finally
			{
				if (File.Exists(archive))
					File.Delete(archive);
				if (Directory.Exists(staging))
					Directory.Delete(staging, recursive: true);
			}

			return destination;
		}
		finally
		{
			mutex.ReleaseMutex();
		}
	}

	private static string Run(string directory, params string[] arguments)
	{
		var start = new ProcessStartInfo("git")
		{
			WorkingDirectory = directory,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);

		using var process = new Process { StartInfo = start, };
		try
		{
			_ = process.Start();
		}
		catch (System.ComponentModel.Win32Exception exception)
		{
			throw new ProjectException($"Git is required to restore uncached Git dependencies: {exception.Message}");
		}

		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new ProjectException($"Git restore failed: {error.GetAwaiter().GetResult().Trim()}");

		return output.GetAwaiter().GetResult();
	}
}
