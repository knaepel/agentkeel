using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AgentKeel.Core.Intake;

/// <summary>A ref resolved to a commit, and the folder inside the repository.</summary>
public sealed record ResolvedGit(GitLocation Location, string Ref, string Commit, string? Path);

/// <summary>
/// Reads a repository over plain HTTPS without git and without API quota: the ref list from
/// <c>info/refs</c> (GitHub, GitLab, Forgejo, Gitea), then one archive of the commit.
/// </summary>
public static class GitArchive
{
    private const long MaxBytes = 64L * 1024 * 1024;
    private const int MaxEntries = 10_000;

    public static async Task<ResolvedGit> ResolveAsync(GitLocation location, HttpClient http, CancellationToken ct)
    {
        var (refs, head) = await RefsAsync(location, http, ct).ConfigureAwait(false);
        string? reference = location.Ref;
        var path = location.Path;
        if (location.RefAndPath is { } combined)
        {
            // Longest ref that prefixes "ref/path": branch names may contain slashes.
            var names = refs.Keys
                .Select(Short)
                .Where(r => combined == r || combined.StartsWith(r + "/", StringComparison.Ordinal))
                .OrderByDescending(r => r.Length)
                .ToList();
            reference = names.FirstOrDefault() ?? combined.Split('/')[0];
            var rest = combined.Length > reference.Length ? combined[(reference.Length + 1)..] : string.Empty;
            path = rest.Length > 0 ? rest : location.Path;
        }

        if (reference is null)
        {
            reference = head is null ? "HEAD" : Short(head);
        }
        var commit = IsSha(reference) ? reference : Commit(refs, reference)
            ?? throw new InvalidOperationException($"{location.Repository} has no branch or tag '{reference}'.");
        return new ResolvedGit(location, reference, commit, string.IsNullOrEmpty(path) ? null : path.Trim('/'));
    }

    /// <summary>Downloads and extracts the commit; returns the repository root inside <paramref name="target"/>.</summary>
    public static async Task<string> DownloadAsync(ResolvedGit resolved, string target, HttpClient http, CancellationToken ct)
    {
        var location = resolved.Location;
        var urls = location.IsGitHub
            ? [$"https://codeload.github.com/{location.Repository}/tar.gz/{resolved.Commit}"]
            : location.IsGitLab
                ? new[] { $"{location.WebUrl}/-/archive/{resolved.Commit}/archive.tar.gz" }
                : [$"{location.WebUrl}/archive/{resolved.Commit}.tar.gz", $"{location.WebUrl}/-/archive/{resolved.Commit}/archive.tar.gz"];

        foreach (var url in urls)
        {
            using var response = await http.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }
            var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                await ExtractTarGzAsync(stream, target, ct).ConfigureAwait(false);
            }
            return SingleTopFolder(target);
        }
        throw new InvalidOperationException($"Could not download {location.Repository} at {resolved.Commit[..Math.Min(12, resolved.Commit.Length)]}.");
    }

    /// <summary>Downloads a .zip, .skill, .tar.gz or a single SKILL.md into <paramref name="target"/>.</summary>
    public static async Task<string> DownloadArchiveAsync(string url, string target, HttpClient http, CancellationToken ct)
    {
        using var response = await http.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            if (url.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(target);
                var file = Path.Combine(target, "SKILL.md");
                var output = File.Create(file);
                await using (output.ConfigureAwait(false))
                {
                    await CopyLimitedAsync(stream, output, ct).ConfigureAwait(false);
                }
                return target;
            }
            if (url.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || url.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
            {
                await ExtractTarGzAsync(stream, target, ct).ConfigureAwait(false);
            }
            else
            {
                var buffer = new MemoryStream();
                await CopyLimitedAsync(stream, buffer, ct).ConfigureAwait(false);
                buffer.Position = 0;
                ExtractZip(buffer, target);
            }
        }
        return target;
    }

    /// <summary>Extracts a .zip or .skill file safely: no paths outside the target, no links, size limits.</summary>
    public static void ExtractZip(Stream stream, string target)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.Entries.Count > MaxEntries || zip.Entries.Sum(e => e.Length) > MaxBytes)
        {
            throw new InvalidOperationException("The archive is too large.");
        }
        var root = Path.GetFullPath(target);
        foreach (var entry in zip.Entries)
        {
            var destination = Inside(root, entry.FullName);
            if (destination is null)
            {
                continue;
            }
            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    internal static async Task ExtractTarGzAsync(Stream stream, string target, CancellationToken ct)
    {
        var root = Path.GetFullPath(target);
        Directory.CreateDirectory(root);
        var gzip = new GZipStream(stream, CompressionMode.Decompress);
        await using (gzip.ConfigureAwait(false))
        {
            var reader = new TarReader(gzip);
            await using (reader.ConfigureAwait(false))
            {
                long total = 0;
                var count = 0;
                while (await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false) is { } entry)
                {
                    if (++count > MaxEntries || (total += entry.Length) > MaxBytes)
                    {
                        throw new InvalidOperationException("The archive is too large.");
                    }
                    // Links are skipped: they could point outside the skill.
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.Directory))
                    {
                        continue;
                    }
                    if (Inside(root, entry.Name) is not { } destination)
                    {
                        continue;
                    }
                    if (entry.EntryType == TarEntryType.Directory)
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    await entry.ExtractToFileAsync(destination, overwrite: true, ct).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>The ref list of a repository: <c>refs/heads/main → sha</c>, and what HEAD points to.</summary>
    public static async Task<(Dictionary<string, string> Refs, string? Head)> RefsAsync(GitLocation location, HttpClient http, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{location.GitUrl}/info/refs?service=git-upload-pack"));
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{location.WebUrl} is not a public git repository (HTTP {(int)response.StatusCode}).");
        }
        var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return ParseAdvertisement(body);
    }

    /// <summary>Parses git's pkt-line ref advertisement.</summary>
    internal static (Dictionary<string, string> Refs, string? Head) ParseAdvertisement(byte[] body)
    {
        var refs = new Dictionary<string, string>(StringComparer.Ordinal);
        string? head = null;
        var position = 0;
        while (position + 4 <= body.Length)
        {
            if (!int.TryParse(Encoding.ASCII.GetString(body, position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var length))
            {
                break;
            }
            if (length == 0)
            {
                position += 4;
                continue;
            }
            if (length < 4 || position + length > body.Length)
            {
                break;
            }
            var line = Encoding.UTF8.GetString(body, position + 4, length - 4).TrimEnd('\n');
            position += length;
            if (line.StartsWith('#'))
            {
                continue;
            }
            var nul = line.IndexOf('\0', StringComparison.Ordinal);
            var capabilities = nul >= 0 ? line[(nul + 1)..] : string.Empty;
            var refPart = nul >= 0 ? line[..nul] : line;
            var space = refPart.IndexOf(' ', StringComparison.Ordinal);
            if (space == 40)
            {
                refs[refPart[41..]] = refPart[..40];
            }
            foreach (var capability in capabilities.Split(' '))
            {
                if (capability.StartsWith("symref=HEAD:", StringComparison.Ordinal))
                {
                    head = capability["symref=HEAD:".Length..];
                }
            }
        }
        return (refs, head);
    }

    private static string? Commit(Dictionary<string, string> refs, string reference) =>
        refs.GetValueOrDefault("refs/heads/" + reference)
        ?? refs.GetValueOrDefault("refs/tags/" + reference + "^{}")
        ?? refs.GetValueOrDefault("refs/tags/" + reference)
        ?? refs.GetValueOrDefault(reference);

    private static string Short(string reference) =>
        reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? reference[11..]
        : reference.StartsWith("refs/tags/", StringComparison.Ordinal) ? reference[10..].Replace("^{}", string.Empty, StringComparison.Ordinal)
        : reference;

    private static bool IsSha(string value) => value.Length == 40 && value.All(char.IsAsciiHexDigitLower);

    private static string? Inside(string root, string relative)
    {
        var clean = relative.Replace('\\', '/').TrimStart('/');
        if (clean.Length == 0 || clean.Split('/').Any(p => p == ".."))
        {
            return null;
        }
        var full = Path.GetFullPath(Path.Combine(root, clean));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    /// <summary>Archives of git hosts wrap everything in one folder (<c>repo-sha/</c>); return that folder.</summary>
    private static string SingleTopFolder(string target)
    {
        var entries = Directory.GetFileSystemEntries(target);
        return entries.Length == 1 && Directory.Exists(entries[0]) ? entries[0] : target;
    }

    private static async Task CopyLimitedAsync(Stream source, Stream destination, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if ((total += read) > MaxBytes)
            {
                throw new InvalidOperationException("The download is too large.");
            }
            await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
    }
}
