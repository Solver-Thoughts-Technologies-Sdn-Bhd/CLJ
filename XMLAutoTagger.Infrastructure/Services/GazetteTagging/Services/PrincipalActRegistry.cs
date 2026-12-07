using System.Text.Json;
using System.Text.RegularExpressions;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Lookup table for the principal Act/Enactment that an amending enactment changes.
    /// The PDF only says "Civil List Enactment 1959"; the XML needs the DFN id, the
    /// revised number and the revised title, which come from Data/principal-acts.json.
    /// </summary>
    public class PrincipalActRegistry
    {
        private readonly List<PrincipalActInfo> _items = new();

        public PrincipalActRegistry(string jsonPath)
        {
            if (!File.Exists(jsonPath)) return;

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var items = JsonSerializer.Deserialize<List<PrincipalActInfo>>(File.ReadAllText(jsonPath), options);
            if (items != null) _items.AddRange(items);
        }

        public PrincipalActInfo? Find(string title)
        {
            string key = Key(title);
            return _items.FirstOrDefault(i => Key(i.Title) == key || Key(i.TitleMs) == key);
        }

        private static string Key(string s) => Regex.Replace(s ?? string.Empty, "[^A-Za-z0-9]", "").ToUpperInvariant();
    }

    public class PrincipalActInfo
    {
        /// <summary>Title as written in the amending text, e.g. "Civil List Enactment 1959".</summary>
        public string Title { get; set; } = string.Empty;
        /// <summary>PRINCIPALACTDFN, e.g. MY_BE_SOA_2010_0007</summary>
        public string Dfn { get; set; } = string.Empty;
        /// <summary>PRINCIPALACTNO, e.g. ENACTMENT 7</summary>
        public string No { get; set; } = string.Empty;
        /// <summary>PRINCIPALACTTITLE, e.g. CIVIL LIST ENACTMENT 1959 (REVISED 2010)</summary>
        public string RevisedTitle { get; set; } = string.Empty;

        // ---- Malay version of the same principal act ----
        /// <summary>Title as written in the Malay text, e.g. "Enakmen Peruntukan DiRaja 1959".</summary>
        /// <summary>SUBJECT of subsidiary legislation made under this act, e.g. "PUBLIC LAW; UTILITIES".</summary>
        public string Subject { get; set; } = string.Empty;

        public string TitleMs { get; set; } = string.Empty;
        public string DfnMs { get; set; } = string.Empty;
        public string NoMs { get; set; } = string.Empty;
        public string RevisedTitleMs { get; set; } = string.Empty;
    }
}
