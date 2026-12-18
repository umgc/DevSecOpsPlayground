using CaPPMS.Model;
using iTextSharp.text;
using iTextSharp.text.pdf;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;

namespace CaPPMS.Data
{
    public class ProjectManagerService : IIdeaManager, ICommentManager
    {
        public static event EventHandler? ProjectIdeasChanged;

        private static readonly object fileSyncLock = new object();
        private readonly string localProjectDbFilePath;

        public static DirectoryInfo BaseDirInfo { get; } = new (Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "StoredData"));

        public ProjectManagerService() : this("projects.json") { }

        public ProjectManagerService(string localProjectFileDBName)
        {
            if (!BaseDirInfo.Exists)
            {
                BaseDirInfo.Create();
            }

            localProjectDbFilePath = Path.Combine(BaseDirInfo.FullName, localProjectFileDBName);

            var projectsDbFile = new FileInfo(localProjectDbFilePath);


            FileManager = new LocalProjectFilesManager();

            ProjectIdeasChanged += ProjectManagerService_ProjectIdeasChanged;
            if (!projectsDbFile.Exists)
            {
                return;
            }

            var ideas = JsonConvert.DeserializeObject<Dictionary<Guid, ProjectInformation>>(File.ReadAllText(projectsDbFile.FullName));

            if (ideas == null)
            {
                return;
            }

            foreach (var idea in ideas)
            {
                idea.Value.IsDirty = false;
                _ = ProjectIdeas.TryAdd(idea.Key, idea.Value);
            }
        }

        public ConcurrentDictionary<Guid, ProjectInformation> ProjectIdeas { get; } = new ();

        public IProjectFileManager FileManager { get; private set; }

        public int MaxNumberOfFiles => GetIntSetting("MaxNumberOfFiles", 10);

        public long MaxMBSizePerFile => 1024L * 1024L * GetIntSetting("MaxMBSizePerFile", 20);

        private static int GetIntSetting(string key, int defaultValue)
        {
            return int.TryParse(Program.GetConfigurationSetting(key), out int value) ? value : defaultValue;
        }

        public IEnumerable<string> GetIdeaTitles()
        {
            foreach (var project in this.ProjectIdeas.Values)
            {
                yield return project.ProjectTitle;
            }
        }

        public async Task<bool> AddAsync(ProjectInformation idea)
        {
            foreach(var file in idea.Attachments)
            {
                if (file.BrowserFile == null) continue;
                using var stream = file.BrowserFile.OpenReadStream(MaxMBSizePerFile);
                file.Location = await FileManager.SaveAsync(stream, file.File_ID.ToString(), file.Name);
            }

            if (!ProjectIdeas.TryAdd(idea.ProjectID, idea))
            {
                return false;
            }

            ProjectIdeasChanged?.Invoke(ProjectIdeas.Values, EventArgs.Empty);
            return true;
        }

        public void NotifyProjectIdeasChanged()
        {
            ProjectIdeasChanged?.Invoke(this, EventArgs.Empty);
        }

        public async Task<string> RemoveAsync(ProjectInformation idea, IPrincipal user)
        {
            string error = string.Empty;

            if (this.ProjectIdeas.TryGetValue(idea.ProjectID, out _))
            {
                foreach(var file in idea.Attachments)
                {
                    string? fileError = await this.FileManager.DeleteAsync(file.Location, user);

                    if (!string.IsNullOrEmpty(fileError) && !fileError.StartsWith("File does not exist."))
                    {
                        error += fileError + "<br/>";
                    }
                }

                // Delete any exported files
                foreach(var file in BaseDirInfo.GetFiles($"{idea.ProjectID}*", SearchOption.AllDirectories))
                {
                    file.Delete();
                }

                if (string.IsNullOrEmpty(error))
                {
                    _ = this.ProjectIdeas.Remove(idea.ProjectID, out _);
                    ProjectIdeasChanged?.Invoke(this.ProjectIdeas.Values, EventArgs.Empty);
                }
            }

            return error;
        }

        public async Task<string?> RemoveFileAsync(ProjectInformation idea, ProjectFile file, IPrincipal user)
        {
            if (!ProjectIdeas.TryGetValue(idea.ProjectID, out ProjectInformation? existingProjectInformation))
            {
                return "Project was not found.";
            }

            idea.Attachments.Remove(file);
            if (ProjectIdeas.TryUpdate(idea.ProjectID, idea, existingProjectInformation))
            {
                ProjectIdeasChanged?.Invoke(ProjectIdeas.Values, EventArgs.Empty);
            }
            else
            {
                return null;
            }
            return await this.FileManager.DeleteAsync(file.Location, user);
        }

        public async Task<bool> UpdateAsync(ProjectInformation idea)
        {
            if (ProjectIdeas.TryGetValue(idea.ProjectID, out ProjectInformation? existingProjectInformation))
            {
                foreach (var file in idea.Attachments)
                {
                    if (file.BrowserFile == null)
                    {
                        Console.Error.WriteLine("Existing contains: " + file.File_ID);
                        continue;
                    }

                    using var stream = file.BrowserFile.OpenReadStream(MaxMBSizePerFile);
                    file.Location = await FileManager.SaveAsync(stream, file.File_ID.ToString(), file.Name);
                }

                bool completed;
                if (completed = ProjectIdeas.TryUpdate(idea.ProjectID, idea, ProjectIdeas[idea.ProjectID]))
                {
                    Console.Error.WriteLine("Successfully updated: " + idea.ProjectID);
                    ProjectIdeasChanged?.Invoke(ProjectIdeas.Values, EventArgs.Empty);
                    return true;
                }
            }
            return false;
        }

        public async Task<string> DeleteAsync(ProjectInformation? idea, IPrincipal user)
        {
            if (idea == null)
            {
                return "Idea was null";
            }

            return await RemoveAsync(idea, user);
        }
        
        public async Task<string> ExportAsync(ProjectInformation? idea)
        {
            if (idea == null)
            {
                return "Idea was null";
            }

            int port = 443;
            string hostName = Program.GetConfigurationSetting("Host") ?? "localhost";

            if (hostName.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                port = Convert.ToInt32(Program.GetConfigurationSetting("ASPNETCORE_HTTPS_PORT"));
            }

            // Get the fonts used by UMGC.
            // https://www.umgc.edu/documents/upload/umgc-logo-brand-standards.pdf
            var headLineFont = FontFactory.GetFont("Montserrat", 16f);
            var bodyFont = FontFactory.GetFont("Roboto", 12f);

            // Set up the document.
            // TODO: [willywil548] Page size should be set by user in some setting
            Document pdf = new Document(PageSize.Letter, 25f, 25f, 25f, 35f);
            pdf.AddTitle(idea.ProjectTitle);
            pdf.AddAuthor($"{idea.FirstName} {idea.LastName}");
            pdf.AddCreationDate();
            pdf.AddKeywords("UMGC");
            pdf.AddKeywords("SWEN");
            pdf.AddKeywords("Capstone");
            pdf.AddSubject($"Project Export: {idea.ProjectTitle}");

            // Create the document/
            using(var ms = new MemoryStream())
            {
                PdfWriter writer = PdfWriter.GetInstance(pdf, ms);
                var headerTitle = idea.Status.Equals("New") ? $"UMGC Project Proposal:{idea.ProjectTitle}" : $"Approved UMGC Project:{idea.ProjectTitle}";
                writer.PageEvent = new PdfHeaderFooter(headerTitle, $"All Right Reserved {DateTime.Now.Year} SWEN670 Summer 2021", FontFactory.GetFont("Montserrat", 16f, BaseColor.White));
                pdf.Open();

                var headerSpacing = new Paragraph(Environment.NewLine);
                headerSpacing.SpacingAfter = 12f;
                pdf.Add(headerSpacing);

                // Add Exportable Fields.
                // This excludes attachments. Attachments will be added at the end.
                foreach (var exportedField in idea.GetExportableInformation())
                {
                    if (exportedField.Item2 is List<ProjectFile>)
                    {
                        continue;
                    }

                    // Links are a collection: render every non-empty link as its
                    // own titled line instead of one scalar value per field.
                    if (exportedField.Item2 is IEnumerable<ProjectLink> projectLinks)
                    {
                        var projectLinkList = projectLinks
                            .Where(projectLink => projectLink != null && !string.IsNullOrWhiteSpace(projectLink.Url))
                            .ToList();

                        if (projectLinkList.Count == 0)
                        {
                            continue;
                        }

                        var linksTitleChunk = new Chunk($"{exportedField.Item1}:", headLineFont);
                        linksTitleChunk.SetUnderline(2f, -2f);
                        var linksTitle = new Paragraph(linksTitleChunk);
                        linksTitle.SpacingAfter = 1f;
                        pdf.Add(linksTitle);

                        foreach (var projectLink in projectLinkList)
                        {
                            var linkItem = new Paragraph($"\t\t{projectLink.DisplayName}: {projectLink.Url}", bodyFont);
                            linkItem.SpacingAfter = 1f;
                            pdf.Add(linkItem);
                        }

                        continue;
                    }

                    if (string.IsNullOrEmpty(exportedField.Item2.ToString()))
                    {
                        continue;
                    }

                    var propertyTitleChunk = new Chunk($"{exportedField.Item1}:", headLineFont);
                    propertyTitleChunk.SetUnderline(2f, -2f);
                    var itemTitle = new Paragraph(propertyTitleChunk);
                    itemTitle.SpacingAfter = 1f;
                    var item = new Phrase($"\t\t{exportedField.Item2}", bodyFont);
                    itemTitle.Add(item);

                    pdf.Add(itemTitle);
                }

                if (idea.Attachments.Count > 0)
                {
                    var filesPara = new Paragraph(Environment.NewLine, headLineFont);
                    filesPara.SpacingBefore = 12f;
                    filesPara.SpacingAfter = 9f;
                    filesPara.KeepTogether = true;
                    var attachedFilesTitle = new Chunk("Attached Files:", headLineFont);
                    attachedFilesTitle.SetUnderline(2f, -2f);
                    filesPara.Add(attachedFilesTitle);
                    filesPara.Add(new Chunk(Environment.NewLine, bodyFont));

                    foreach (var attachedFile in idea.Attachments)
                    {
                        string host = port == 443 ? hostName : $"{hostName}:{port}";

                        if (Uri.TryCreate($"https://{host}/download/{attachedFile.Location}", UriKind.Absolute, out Uri? uri))
                        {
                            var ideaLink = new Anchor(attachedFile.Name, FontFactory.GetFont("Roboto", 12f, BaseColor.Red));
                            ideaLink.Reference = uri.AbsoluteUri;
                            filesPara.Add(ideaLink);
                            filesPara.Add(new Phrase(Environment.NewLine));
                        }
                    }

                    pdf.Add(filesPara);
                }

                pdf.Close();

                return await FileManager.SaveAsync(ms, idea.ProjectID.ToString(), $"{idea.ProjectTitle}-Contact.pdf");
            }
        }

        public void CompleteProject(ProjectInformation idea)
        {
            Guid projID = idea.ProjectID;
            ICollection<Guid> ids = ProjectIdeas.Keys;
            if (ProjectIdeas.TryGetValue(idea.ProjectID, out ProjectInformation? project))
            {
                project.Status = idea.Status;
                project.SemesterTerm = idea.SemesterTerm;
                project.SemesterYear = idea.SemesterYear;
                project.CompletedDocuments = idea.CompletedDocuments;
                ProjectIdeasChanged?.Invoke(this.ProjectIdeas.Values, EventArgs.Empty);
            }
        }

        public void AddComment(Comment comment)
        {
            if(ProjectIdeas.TryGetValue(comment.ProjectID, out ProjectInformation? project))
            {
                project.Comments.Add(comment);
                ProjectIdeasChanged?.Invoke(ProjectIdeas.Values, EventArgs.Empty);
            }
        }

        public void DeleteComment(Comment comment)
        {
            if (ProjectIdeas.TryGetValue(comment.ProjectID, out ProjectInformation? project))
            {
                project.Comments.Remove(comment.CommentId);
                ProjectIdeasChanged?.Invoke(ProjectIdeas.Values, EventArgs.Empty);
            }
        }

        public IEnumerable<Comment> GetComments(Guid projectID)
        {
            if(ProjectIdeas.TryGetValue(projectID, out ProjectInformation? project))
            {
                List<Comment> comments = new List<Comment>();
                foreach(Comment comment in project.Comments.Values)
                {
                    comments.Add(comment);
                }

                return comments.OrderByDescending(c => c.UpdateDateTime);
            }

            return new List<Comment>();
        }

        private void ProjectManagerService_ProjectIdeasChanged(object? sender, EventArgs? e)
        {
            // Synchronous, lock-serialized persistence so a mutation is written before the caller continues
            // and failures surface to the caller instead of being swallowed by an async void continuation.
            lock (fileSyncLock)
            {
                File.WriteAllText(localProjectDbFilePath, JsonConvert.SerializeObject(ProjectIdeas, Formatting.Indented));
            }
        }
    }
}
