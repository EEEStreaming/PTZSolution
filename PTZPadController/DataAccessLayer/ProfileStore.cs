using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PTZPadController.DataAccessLayer
{
    /// <summary>Personal settings of a user profile: the speeds (CamSpeed) and the mapping of the pads (GamePads).</summary>
    public class ProfileModel
    {
        public Dictionary<string, short> CamSpeed = new Dictionary<string, short>();
        public List<HIDGamePadModel> GamePads = new List<HIDGamePadModel>();
    }

    /// <summary>
    /// User profiles: <c>Profiles\&lt;Name&gt;.json</c> next to the configuration file, each one with its own
    /// speeds and pad mapping. The "Default" profile is the configuration file itself. The active profile is
    /// remembered in <c>Profiles\active.txt</c>. The cameras and the ATEM stay in the configuration file, common to all.
    /// </summary>
    public class ProfileStore
    {
        public const string DefaultName = "Default";
        public const string FolderName = "Profiles";
        public const string ActiveFileName = "active.txt";
        public const int MaxNameLength = 40;

        // File names Windows keeps for its devices.
        private static readonly HashSet<string> ReservedNames = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL" }
                .Concat(Enumerable.Range(1, 9).Select(i => "COM" + i))
                .Concat(Enumerable.Range(1, 9).Select(i => "LPT" + i)));

        public ProfileStore(string configurationFile)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(configurationFile ?? "Configuration.json"));
            Folder = Path.Combine(folder, FolderName);
        }

        public string Folder { get; }

        public static bool IsDefault(string name) => string.Equals(name, DefaultName, StringComparison.OrdinalIgnoreCase);

        public string PathOf(string name) => Path.Combine(Folder, name + ".json");

        /// <summary>"Default" first, then the profiles of the folder in alphabetical order.</summary>
        public IReadOnlyList<string> Names
        {
            get
            {
                var names = new List<string> { DefaultName };
                if (Directory.Exists(Folder))
                    names.AddRange(Directory.GetFiles(Folder, "*.json")
                        .Select(Path.GetFileNameWithoutExtension)
                        .Where(n => !IsDefault(n))
                        .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase));
                return names;
            }
        }

        public bool Exists(string name) => IsDefault(name) || (!string.IsNullOrWhiteSpace(name) && File.Exists(PathOf(name)));

        /// <summary>Profile chosen last; "Default" when none was chosen or its file is gone.</summary>
        public string ReadActive()
        {
            try
            {
                string file = Path.Combine(Folder, ActiveFileName);
                if (File.Exists(file))
                {
                    string name = File.ReadAllText(file).Trim();
                    if (!IsDefault(name) && Exists(name))
                        return Names.First(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                PTZLogger.Log.Warn(ex, "Unable to read the active profile");
            }
            return DefaultName;
        }

        public void WriteActive(string name)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, ActiveFileName), name ?? DefaultName);
        }

        public ProfileModel Load(string name)
        {
            var profile = JsonConvert.DeserializeObject<ProfileModel>(File.ReadAllText(PathOf(name)), new StringEnumConverter());
            return profile ?? new ProfileModel();
        }

        public void Save(string name, ProfileModel profile)
        {
            Directory.CreateDirectory(Folder);
            var serializer = new JsonSerializer { Formatting = Formatting.Indented };
            serializer.Converters.Add(new StringEnumConverter());
            using (var file = File.CreateText(PathOf(name)))
                serializer.Serialize(file, profile);
        }

        /// <summary>Why <paramref name="name"/> cannot be the name of a new profile, null when it can.</summary>
        public string CheckNewName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "Enter a name for the profile.";
            if (name != name.Trim() || name.EndsWith("."))
                return "The name cannot start or end with a space, nor end with a dot.";
            if (name.Length > MaxNameLength)
                return $"The name is too long ({MaxNameLength} characters at most).";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return "The name cannot contain these characters: \\ / : * ? \" < > |";
            if (ReservedNames.Contains(name.Split('.')[0].ToUpperInvariant()))
                return "This name is reserved by Windows.";
            if (Exists(name))
                return $"The profile \"{name}\" already exists.";
            return null;
        }
    }
}
