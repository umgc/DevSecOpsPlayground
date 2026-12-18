using CaPPMS.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Linq;

namespace CaPPMSTests.Model
{
    /// <summary>
    /// Covers the Phase-3 typed link model: <see cref="ProjectLink"/> itself,
    /// the legacy Url/Github/VideoLink shims on <see cref="ProjectInformation"/>,
    /// and serialization (including migration of pre-Phase-3 project files).
    /// </summary>
    [TestClass]
    public class ProjectLinkTests
    {
        // ---------- ProjectLink ----------

        [TestMethod]
        public void ProjectLink_DisplayNameFallsBackToTypeDefault()
        {
            Assert.AreEqual("Website", new ProjectLink(LinkType.Website, "https://a").DisplayName);
            Assert.AreEqual("GitHub", new ProjectLink(LinkType.GitHub, "https://b").DisplayName);
            Assert.AreEqual("Video", new ProjectLink(LinkType.Video, "https://c").DisplayName);
            Assert.AreEqual("Link", new ProjectLink(LinkType.Other, "https://d").DisplayName);
        }

        [TestMethod]
        public void ProjectLink_DisplayNameUsesTrimmedCustomLabelWhenSet()
        {
            var link = new ProjectLink(LinkType.Other, "https://demo", "  Demo Day  ");
            Assert.AreEqual("Demo Day", link.DisplayName);
        }

        [TestMethod]
        public void ProjectLink_IconClassIsTypeSpecific()
        {
            Assert.AreEqual("fas fa-globe", new ProjectLink(LinkType.Website, "https://a").IconClass);
            Assert.AreEqual("fab fa-github", new ProjectLink(LinkType.GitHub, "https://b").IconClass);
            Assert.AreEqual("fas fa-video", new ProjectLink(LinkType.Video, "https://c").IconClass);
            Assert.AreEqual("fas fa-link", new ProjectLink(LinkType.Other, "https://d").IconClass);
        }

        [TestMethod]
        public void ProjectLink_ToStringIncludesDisplayNameAndUrl()
        {
            var link = new ProjectLink(LinkType.GitHub, "https://github.com/x/y", "Repo");
            Assert.AreEqual("Repo: https://github.com/x/y", link.ToString());
        }

        [TestMethod]
        public void ProjectLink_JsonRoundTripPreservesFields()
        {
            var link = new ProjectLink(LinkType.GitHub, "https://github.com/x/y", "Repo");
            string json = JsonConvert.SerializeObject(link);

            // The enum must serialize as its name, not an int, and the computed
            // properties must not leak into the payload.
            StringAssert.Contains(json, "\"type\":\"GitHub\"");
            Assert.IsFalse(json.Contains("DisplayName"));
            Assert.IsFalse(json.Contains("IconClass"));

            var restored = JsonConvert.DeserializeObject<ProjectLink>(json)!;
            Assert.AreEqual(LinkType.GitHub, restored.Type);
            Assert.AreEqual("https://github.com/x/y", restored.Url);
            Assert.AreEqual("Repo", restored.Label);
        }

        // ---------- ProjectInformation legacy shims ----------

        [TestMethod]
        public void NewProject_HasNoLinksAndEmptyLegacyProperties()
        {
            var project = new ProjectInformation();
            Assert.IsNotNull(project.Links);
            Assert.AreEqual(0, project.Links.Count);
            Assert.AreEqual(string.Empty, project.Url);
            Assert.AreEqual(string.Empty, project.Github);
            Assert.AreEqual(string.Empty, project.VideoLink);
        }

        [TestMethod]
        public void SettingLegacyProperties_CreatesTypedLinks()
        {
            var project = new ProjectInformation
            {
                Url = "https://example.com",
                Github = "https://github.com/a/b",
                VideoLink = "https://video.example.com/1"
            };

            Assert.AreEqual(3, project.Links.Count);
            Assert.AreEqual(LinkType.Website, project.Links.First(l => l.Url == "https://example.com").Type);
            Assert.AreEqual(LinkType.GitHub, project.Links.First(l => l.Url == "https://github.com/a/b").Type);
            Assert.AreEqual(LinkType.Video, project.Links.First(l => l.Url == "https://video.example.com/1").Type);

            // The shims read back through the same links.
            Assert.AreEqual("https://example.com", project.Url);
            Assert.AreEqual("https://github.com/a/b", project.Github);
            Assert.AreEqual("https://video.example.com/1", project.VideoLink);
        }

        [TestMethod]
        public void SettingLegacyPropertyToEmpty_RemovesItsLink()
        {
            var project = new ProjectInformation
            {
                Url = "https://example.com",
                Github = "https://github.com/a/b"
            };

            project.Url = "";
            Assert.AreEqual(1, project.Links.Count);
            Assert.AreEqual(LinkType.GitHub, project.Links[0].Type);

            project.Github = null!;
            Assert.AreEqual(0, project.Links.Count);
        }

        [TestMethod]
        public void LegacySetters_UpdateFirstLinkOfTheirTypeOnly()
        {
            var project = new ProjectInformation();
            project.Links.Add(new ProjectLink(LinkType.Website, "https://first"));
            project.Links.Add(new ProjectLink(LinkType.Website, "https://second"));

            project.Url = "https://updated";

            Assert.AreEqual(2, project.Links.Count);
            Assert.AreEqual("https://updated", project.Links[0].Url);
            Assert.AreEqual("https://second", project.Links[1].Url);
            Assert.AreEqual("https://updated", project.Url);
        }

        [TestMethod]
        public void LegacySetters_MarkProjectDirty()
        {
            var project = new ProjectInformation();
            project.Url = "https://example.com";
            Assert.IsTrue(project.IsDirty);
        }

        [TestMethod]
        public void LinksSetter_ReplacesListAndToleratesNull()
        {
            var project = new ProjectInformation();
            project.Links.Add(new ProjectLink());

            project.Links = new List<ProjectLink> { new ProjectLink(LinkType.Video, "https://v") };
            Assert.AreEqual(1, project.Links.Count);
            Assert.AreEqual(LinkType.Video, project.Links[0].Type);

            project.Links = null!;
            Assert.IsNotNull(project.Links);
            Assert.AreEqual(0, project.Links.Count);
        }

        // ---------- Serialization / migration ----------

        [TestMethod]
        public void Deserialize_LegacyFile_MaterializesLinks()
        {
            // Shape written by the pre-Phase-3 serializer: only the legacy keys.
            const string legacyJson = @"{
                ""ProjectTitle"": ""Old Project"",
                ""ProjectDescription"": ""Saved before typed links existed."",
                ""Url"": ""https://old.example.com"",
                ""Github"": ""https://github.com/old/repo"",
                ""VideoLink"": ""https://video.example.com/1""
            }";

            var project = JsonConvert.DeserializeObject<ProjectInformation>(legacyJson)!;

            Assert.AreEqual(3, project.Links.Count);
            Assert.AreEqual("https://old.example.com", project.Url);
            Assert.AreEqual("https://github.com/old/repo", project.Github);
            Assert.AreEqual("https://video.example.com/1", project.VideoLink);
        }

        [TestMethod]
        public void Serialize_RoundTrip_PreservesAnyNumberOfTypeLinks()
        {
            var project = new ProjectInformation
            {
                ProjectTitle = "Typed Links",
                ProjectDescription = "Checks that every link survives a save/load cycle."
            };
            project.Links.Add(new ProjectLink(LinkType.Website, "https://a.example.com"));
            project.Links.Add(new ProjectLink(LinkType.Website, "https://b.example.com"));
            project.Links.Add(new ProjectLink(LinkType.GitHub, "https://github.com/a/b"));
            project.Links.Add(new ProjectLink(LinkType.Other, "https://demo.example.com", "Demo Day"));

            string json = JsonConvert.SerializeObject(project);
            var restored = JsonConvert.DeserializeObject<ProjectInformation>(json)!;

            Assert.AreEqual(4, restored.Links.Count);
            Assert.AreEqual(2, restored.Links.Count(l => l.Type == LinkType.Website));
            Assert.AreEqual("Demo Day", restored.Links.First(l => l.Type == LinkType.Other).DisplayName);

            // Legacy shims still reflect the first link of each type.
            Assert.AreEqual("https://a.example.com", restored.Url);
            Assert.AreEqual("https://github.com/a/b", restored.Github);
            Assert.AreEqual(string.Empty, restored.VideoLink);
        }

        [TestMethod]
        public void Deserialize_NewFormatFile_DoesNotDuplicateLinks()
        {
            // A file written by the new serializer carries both the Links array
            // and the legacy shim keys; loading must converge on one link set.
            var project = new ProjectInformation { ProjectTitle = "Convergence" };
            project.Links.Add(new ProjectLink(LinkType.Website, "https://example.com"));

            string json = JsonConvert.SerializeObject(project);
            StringAssert.Contains(json, "\"Links\"");
            StringAssert.Contains(json, "\"Url\"");

            var restored = JsonConvert.DeserializeObject<ProjectInformation>(json)!;

            Assert.AreEqual(1, restored.Links.Count);
            Assert.AreEqual("https://example.com", restored.Url);
        }
    }
}