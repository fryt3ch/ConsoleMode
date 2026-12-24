namespace ConsoleMode.Features.Display.Profiles;

internal sealed record ProfileEntry(string Id, string Name, string Path);

internal sealed class ProfileIndex
{
    private readonly object _gate = new();
    private readonly string _profilesDirectory;

    private List<ProfileEntry>? _entries;
    private Dictionary<string, ProfileEntry>? _byId;
    private Dictionary<string, string>? _nameToId;
    private Dictionary<string, DateTime>? _entryStamps;
    private long _lastIndexCheckTick;

    public ProfileIndex(string profilesDirectory)
    {
        _profilesDirectory = profilesDirectory;
    }

    public void EnsureDirectory() => Directory.CreateDirectory(_profilesDirectory);

    public string GetPath(string name) => Path.Combine(_profilesDirectory, name + ".json");

    public IReadOnlyList<ProfileEntry> GetEntries()
    {
        EnsureDirectory();

        lock (_gate)
        {
            var now = Environment.TickCount64;

            if (_entries is not null &&
                _entryStamps is not null &&
                _lastIndexCheckTick != 0 &&
                now - _lastIndexCheckTick < 1000)
            {
                return _entries;
            }

            List<string> files;

            try
            {
                files = Directory
                    .EnumerateFiles(_profilesDirectory, "*.json", SearchOption.TopDirectoryOnly)
                    .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to enumerate display profiles", ex);
                return Array.Empty<ProfileEntry>();
            }

            _lastIndexCheckTick = now;

            if (_entries is not null &&
                _entryStamps is not null &&
                files.Count == _entryStamps.Count &&
                files.All(file =>
                    _entryStamps.TryGetValue(file, out var stamp) &&
                    stamp == File.GetLastWriteTimeUtc(file)))
            {
                return _entries;
            }

            var entries = new List<ProfileEntry>(files.Count);
            var stamps = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            var byId = new Dictionary<string, ProfileEntry>(StringComparer.OrdinalIgnoreCase);
            var nameToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var id = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var name = ProfileFileRepository.TryReadName(file) ?? id;

                var entry = new ProfileEntry(id, name, file);
                entries.Add(entry);
                stamps[file] = File.GetLastWriteTimeUtc(file);
                byId[id] = entry;
                nameToId.TryAdd(name, id);
            }

            _entries = entries;
            _entryStamps = stamps;
            _byId = byId;
            _nameToId = nameToId;
            return entries;
        }
    }

    public bool TryResolve(string? reference, out ProfileEntry entry)
    {
        entry = null!;

        if (string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var value = reference.Trim();
        GetEntries();

        lock (_gate)
        {
            if (_byId is not null && _byId.TryGetValue(value, out entry!))
            {
                return true;
            }

            if (_nameToId is not null &&
                _nameToId.TryGetValue(value, out var id) &&
                _byId is not null &&
                _byId.TryGetValue(id, out entry!))
            {
                return true;
            }
        }

        return false;
    }

    public bool NameExists(string name, string? excludeId)
    {
        return GetEntries().Any(entry =>
            !string.Equals(entry.Id, excludeId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _entries = null;
            _byId = null;
            _nameToId = null;
            _entryStamps = null;
            _lastIndexCheckTick = 0;
        }
    }
}
