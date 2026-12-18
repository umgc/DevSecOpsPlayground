using CaPPMS.Data;
using CaPPMS.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CaPPMSTests.Data
{
    /// <summary>
    /// Covers persistence of the Phase-3 typed links through
    /// <see cref="ProjectManagerService"/>, including loading legacy
    /// (pre-Phase-3) project database files.
    /// </summary>
    [TestClass]
    public class ProjectLinksPersistenceTests
    {
        [TestInitialize]
        public void Initialize()
        {
            Cleanup();
        }

        [TestCleanup]
        public void Cleanup()
        {
            // Delete top-level project database files we created.
            foreach (var file in ProjectManagerService.BaseDirInfo.GetFiles())
            {
                try { file.Delete(); } catch (IOException) { }
            }
        }

        private static ProjectInformation CreateProjectWithLinks()
        {
            var project = new ProjectInformation
            {
                ProjectTitle = "Links Persistence",
                ProjectDescription = "Checks that typed links survive a save/load cycle.",
                FirstName = "Test",
                LastName = "User",
                Email = "test@test.com"
            };
            project.Links.Add(new ProjectLink(LinkType.Website, "https://project.example.com"));
            project.Links.Add(new ProjectLink(LinkType.GitHub, "https://github.com/test/links"));
            project.Links.Add(new ProjectLink(LinkType.Other, "https://demo.example.com", "Demo Day"));
            return project;
        }

        [TestMethod]
        public async Task AddAsync_PersistsLinks_ReloadsIntact()
        {
            const string dbName = "links-persistence-test.json";
            var manager = new ProjectManagerService(dbName);
            var project = CreateProjectWithLinks();

            bool added = await manager.AddAsync(project);
            Assert.IsTrue(added);

            // A fresh service instance re-reads the database file from disk.
            var reloaded = new ProjectManagerService(dbName);
            Assert.IsTrue(reloaded.ProjectIdeas.ContainsKey(project.ProjectID));

            var stored = reloaded.ProjectIdeas[project.ProjectID];
            Assert.AreEqual(3, stored.Links.Count);
            CollectionAssert.AreEqual(
                new[] { LinkType.Website, LinkType.GitHub, LinkType.Other },
                stored.Links.Select(l => l.Type).ToArray());
            Assert.AreEqual("https://github.com/test/links", stored.Github);
            Assert.AreEqual("Demo Day", stored.Links.First(l => l.Type == LinkType.Other).DisplayName);
        }

        [TestMethod]
        public void LegacyDatabaseFile_LoadsWithLinksMaterialized()
        {
            const string dbName = "links-legacy-load-test.json";
            var project = CreateProjectWithLinks();

            // Hand-write the file in the legacy (pre-Phase-3) shape: only the
            // fixed link keys existed back then, so the "Other" link is absent.
            var legacyShape = new Dictionary<Guid, object>
            {
                [project.ProjectID] = new
                {
                    project.ProjectID,
                    project.ProjectTitle,
                    project.ProjectDescription,
                    Url = "https://project.example.com",
                    Github = "https://github.com/test/links",
                    VideoLink = string.Empty,
                    Status = "New"
                }
            };

            File.WriteAllText(
                Path.Combine(ProjectManagerService.BaseDirInfo.FullName, dbName),
                JsonConvert.SerializeObject(legacyShape, Formatting.Indented));

            var manager = new ProjectManagerService(dbName);
            Assert.IsTrue(manager.ProjectIdeas.ContainsKey(project.ProjectID));

            var loaded = manager.ProjectIdeas[project.ProjectID];
            Assert.AreEqual(2, loaded.Links.Count); // Website + GitHub; legacy format cannot carry "Other"
            Assert.AreEqual("https://project.example.com", loaded.Url);
            Assert.AreEqual("https://github.com/test/links", loaded.Github);
            Assert.AreEqual(string.Empty, loaded.VideoLink);
        }
    }
}