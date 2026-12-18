using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Linq;

namespace CaPPMS.Model
{
    /// <summary>
    /// The kinds of links a project can carry. Typed so the UI can render each
    /// link appropriately (icon, label) instead of hardcoding one field per kind.
    /// </summary>
    public enum LinkType
    {
        Website,
        GitHub,
        Video,
        Other
    }

    /// <summary>
    /// A single typed URL attached to a project. Projects may carry any number
    /// of links (including several of the same type); the legacy
    /// <c>Url</c>/<c>Github</c>/<c>VideoLink</c> properties on
    /// <see cref="ProjectInformation"/> are shims over the first link of the
    /// matching type for backward compatibility.
    /// </summary>
    public class ProjectLink
    {
        [JsonProperty("type")]
        [JsonConverter(typeof(StringEnumConverter))]
        public LinkType Type { get; set; } = LinkType.Website;

        [JsonProperty("url")]
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// Optional human-readable label. When empty, a type-appropriate
        /// default is used (see <see cref="DisplayName"/>).
        /// </summary>
        [JsonProperty("label")]
        public string Label { get; set; } = string.Empty;

        /// <summary>Label shown in the UI: the custom label when set, else the type default.</summary>
        [JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(Label)
            ? Type switch
            {
                LinkType.GitHub => "GitHub",
                LinkType.Video => "Video",
                LinkType.Website => "Website",
                _ => "Link"
            }
            : Label.Trim();

        /// <summary>Font Awesome icon class for this link type (the site loads font-awesome).</summary>
        [JsonIgnore]
        public string IconClass => Type switch
        {
            LinkType.GitHub => "fab fa-github",
            LinkType.Video => "fas fa-video",
            LinkType.Website => "fas fa-globe",
            _ => "fas fa-link"
        };

        public ProjectLink() { }

        public ProjectLink(LinkType type, string url, string label = "")
        {
            Type = type;
            Url = url ?? string.Empty;
            Label = label ?? string.Empty;
        }

        public override string ToString() => $"{DisplayName}: {Url}";
    }
}