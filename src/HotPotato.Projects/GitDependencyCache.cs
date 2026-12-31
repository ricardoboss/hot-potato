using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace HotPotato.Projects;

internal sealed class GitDependencyCache(string cacheRoot)
{
	public string Resolve(string repository, string reference, string? commit, out string resolvedCommit)
	{
		var key = RepositoryKey(repository);
		var root = Path.Combine(cacheRoot, key);
		Directory.CreateDirectory(root);
		using var mutex = new Mutex(false, $"HotPotato.Git.{key}");

		try
		{
			try { _ = mutex.WaitOne(); }
			catch (AbandonedMutexException) { }

			if (commit is not null && Directory.Exists(Path.Combine(root, commit)))
			{
				resolvedCommit = commit;

				return ValidateSnapshot(Path.Combine(root, commit));
			}

			var mirror = Path.Combine(root, "repository.git");
			if (!Directory.Exists(mirror))
				Run(root, "init", "--bare", mirror);

			Run(mirror, "fetch", "--no-tags", "--", repository, commit ?? reference);
			resolvedCommit = Run(mirror, "rev-parse", "FETCH_HEAD^{commit}").Trim();

			if (commit is not null && !string.Equals(commit, resolvedCommit, StringComparison.Ordinal))
				throw new ProjectException($"Git dependency {repository} did not resolve to locked commit {commit}.");

			var destination = Path.Combine(root, resolvedCommit);

			if (Directory.Exists(destination))
				return ValidateSnapshot(destination);

			var staging = Path.Combine(root, $".restore-{Guid.NewGuid():N}");
			var archive = staging + ".zip";

			try
			{
				Run(mirror, "archive", "--format=zip", $"--output={archive}", resolvedCommit);
				ZipFile.ExtractToDirectory(archive, staging);
				File.WriteAllText(destination + ".sha256", Fingerprint(staging));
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

	internal string ReadSnapshot(string repository, string commit)
	{
		var directory = Path.Combine(cacheRoot, RepositoryKey(repository), commit);
		if (!Directory.Exists(directory))
			throw new ProjectException($"Git dependency {repository} at {commit} is not restored. Run hotpotato restore.");

		return ValidateSnapshot(directory);
	}

	private static string RepositoryKey(string repository) =>
		Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(repository))).ToLowerInvariant();

	private static string ValidateSnapshot(string directory)
	{
		var fingerprint = directory + ".sha256";

		try
		{
			if (File.Exists(fingerprint) && File.ReadAllText(fingerprint) == Fingerprint(directory))
				return directory;
		}
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }

		throw new ProjectException(
			$"Git dependency snapshot is damaged or unverifiable: {directory}. " +
			"Remove that snapshot directory and run hotpotato restore to restore the locked commit.");
	}

	private static string Fingerprint(string directory)
	{
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		Visit(directory);

		return Convert.ToHexString(hash.GetHashAndReset());

		void Visit(string parent)
		{
			foreach (var entry in new DirectoryInfo(parent).EnumerateFileSystemInfos()
				         .OrderBy(entry => entry.Name, StringComparer.Ordinal))
			{
				if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
					throw new IOException("Unexpected link in Git snapshot.");

				var relative = Path.GetRelativePath(directory, entry.FullName)
					.Replace(Path.DirectorySeparatorChar, '/');
				hash.AppendData(Encoding.UTF8.GetBytes(relative + "\0"));

				if (entry is DirectoryInfo)
				{
					hash.AppendData([0]);
					Visit(entry.FullName);
				}
				else
				{
					hash.AppendData([1]);
					using var stream = File.OpenRead(entry.FullName);
					hash.AppendData(SHA256.HashData(stream));
				}
			}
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

		using var process = new Process();
		process.StartInfo = start;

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
