using Newtonsoft.Json;
using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using CaPPMS.Attributes;

namespace CaPPMS.Model
{
    public class ProjectInformation
    {
        [Export]
        [Browsable(false)]
        public Guid ProjectID { get; set; } = Guid.NewGuid();

        /// <summary>
        /// The class/cohort this project belongs to. Matches ClassInformation.ClassId.
        /// Defaults to -1 for projects not yet assigned to a cohort.
        /// </summary>
        [Export]
        [Browsable(false)]
        public long ClassId { get; set; } = -1;

        private string projectTitle = string.Empty;

        private IList<ProjectLink> links = new List<ProjectLink>();

        /// <summary>
        /// All typed links carried by this project — any number of them, of any
        /// type (see <see cref="LinkType"/>). This is the source of truth for
        /// project links. The legacy <see cref="Url"/>, <see cref="Github"/> and
        /// <see cref="VideoLink"/> properties are shims over the first link of
        /// the matching type, kept so existing project files (which only carry
        /// those keys) load unchanged and older consumers keep working.
        /// </summary>
        [Export(true)]
        [DisplayName("Project Links")]
        [Browsable(false)]
        public IList<ProjectLink> Links
        {
            get
            {
                return this.links;
            }
            set
            {
                this.links = value ?? new List<ProjectLink>();
            }
        }

        /// <summary>
        /// Returns the URL of the first link of the given type, or an empty
        /// string when the project carries no link of that type.
        /// </summary>
        private string GetFirstLinkUrl(LinkType type)
        {
            foreach (ProjectLink link in this.links)
            {
                if (link.Type == type)
                {
                    return link.Url ?? string.Empty;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// Backs the legacy link properties: updates the first link of the given
        /// type, or removes it when <paramref name="value"/> is null/empty. A
        /// non-empty value with no existing link of that type appends a new one.
        /// </summary>
        private void SetFirstLinkUrl(LinkType type, string? value)
        {
            ProjectLink? existing = null;
            foreach (ProjectLink link in this.links)
            {
                if (link.Type == type)
                {
                    existing = link;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                if (existing != null)
                {
                    this.links.Remove(existing);
                }
            }
            else if (existing != null)
            {
                existing.Url = value;
            }
            else
            {
                this.links.Add(new ProjectLink(type, value));
            }

            this.IsDirty = true;
        }

        [Export(false)]
        [DisplayName("Video Link")]
        [Browsable(true)]
        public string VideoLink
        {
            get
            {
                return GetFirstLinkUrl(LinkType.Video);
            }
            set
            {
                SetFirstLinkUrl(LinkType.Video, value);
            }
        }

        [Export(true)]
        [Required]
        [StringLength(256, ErrorMessage = "Title is either too short or too long. We have confidence you can figure out which.", MinimumLength = 5)]
        [DisplayName("Project Title")]
        [Browsable(true)]
        [ColumnHeader]
        public string ProjectTitle
        {
            get
            {
                return this.projectTitle;
            }
            set
            {
                this.projectTitle = value;
                this.IsDirty = true;
            }
        }

        private string projectDescription = string.Empty;

        [Export(true)]
        [Required]
        [DisplayName("Project Description")]
        [Browsable(true)]
        [ColumnHeader]
        public string ProjectDescription
        {
            get
            {
                return this.projectDescription;
            }
            set
            {
                this.projectDescription = value;
                this.IsDirty = true;
            }
        }

        private string semesterTerm = string.Empty;

        [Export(true)]
        [DisplayName("Semester Term")]
        [Browsable(true)]
        public string SemesterTerm
        {
            get
            {
                return this.semesterTerm;
            }
            set
            {
                this.semesterTerm = value;
                this.IsDirty = true;
            }
        }

        private string semesterYear = string.Empty;

        [Export(true)]
        [DisplayName("Semester Year")]
        [Browsable(true)]
        public string SemesterYear
        {
            get
            {
                return this.semesterYear;
            }
            set
            {
                this.semesterYear = value;
                this.IsDirty = true;
            }
        }
      
        [Export(false)]
        [DisplayName("Project Website")]
        [Browsable(true)]
        public string Url
        {
            get
            {
                return GetFirstLinkUrl(LinkType.Website);
            }
            set
            {
                SetFirstLinkUrl(LinkType.Website, value);
            }
        }

        [Export(false)]
        [DisplayName("GitHub")]
        [Browsable(true)]
        [SpanIcon("fab fa-github", true)]
        public string Github
        {
            get
            {
                return GetFirstLinkUrl(LinkType.GitHub);
            }
            set
            {
                SetFirstLinkUrl(LinkType.GitHub, value);
            }
        }

        [Export]
        [Browsable(false)]
        private Contact Sponsor { get; set; } = new();

        [Export]
        [Browsable(false)]
        private Contact Submitter { get; set; } = new();

        [Export(true)]
        [Required]
        [StringLength(50, ErrorMessage = "First name is too long.")]
        [DisplayName("First Name")]
        [Browsable(true)]
        public string FirstName
        {
            get
            {
                return this.Submitter.FirstName;
            }
            set
            {
                this.Submitter.FirstName = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [Required]
        [StringLength(50, ErrorMessage = "Last name is too long.")]
        [DisplayName("Last Name")]
        [Browsable(true)]
        public string LastName
        {
            get
            {
                return this.Submitter.LastName;
            }
            set
            {
                this.Submitter.LastName = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [EmailAddress]
        [Browsable(true)]
        public string Email
        {
            get
            {
                return this.Submitter.Email;
            }
            set
            {
                this.Submitter.Email = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [Phone]
        [Browsable(true)]
        public string Phone
        {
            get
            {
                return this.Submitter.Phone;
            }
            set
            {
                this.Submitter.Phone = value;
                this.IsDirty = true;
            }
        }

        // We will export attachments manually.
        [Browsable(true)]
        // Matches the config.
        [AttachmentsNumFilesValidator(50)]
        // Matches the config value. Value is in Mb
        [AttachmentsFileSizeValidator(10)]
        public IList<ProjectFile> Attachments { get; private set; } = new List<ProjectFile>();

        public List<CompletedProjectDocumentation> CompletedDocuments { get; set; } = new List<CompletedProjectDocumentation>();
        

        [DisplayName("Are you the sponsor")]
        [Browsable(true)]
        public bool IsSponsor { get; set; } = true;

        [Export(true)]
        [Required]
        [StringLength(255, ErrorMessage = "Sponsor first name is too long.")]
        [DisplayName("Sponsor First Name")]
        [Browsable(true)]
        public string SponsorFirstName
        {
            get
            {
                return this.Sponsor.FirstName;
            }
            set
            {
                this.Sponsor.FirstName = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [Required]
        [StringLength(255, ErrorMessage = "Sponsor last name is too long.")]
        [DisplayName("Sponsor Last Name")]
        [Browsable(true)]
        public string SponsorLastName
        {
            get
            {
                return this.Sponsor.LastName;
            }
            set
            {
                this.Sponsor.LastName = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [EmailAddress]
        [DisplayName("Sponsor Email")]
        [Browsable(true)]
        public string SponsorEmail
        {
            get
            {
                return this.Sponsor.Email;
            }
            set
            {
                this.Sponsor.Email = value;
                this.IsDirty = true;
            }
        }

        [Export(true)]
        [Phone]
        [DisplayName("Sponsor Phone")]
        [Browsable(true)]
        public string SponsorPhone
        {
            get
            {
                return this.Sponsor.Phone;
            }
            set
            {
                this.Sponsor.Phone = value;
                this.IsDirty = true;
            }
        }

        private string status = "New";

        [ColumnHeader]
        [Browsable(true)]
        public string Status
        {
            get
            {
                return this.status;
            }
            set
            {
                this.status = value;
                this.IsDirty = true;
            }
        }

        [Export(false)]
        [DisplayName("Comments:")]
        public Comments Comments { get; } = new Comments();

        [Browsable(false)]
        [JsonIgnore]
        public bool IsDirty { get; set; } = false;

        public void SetAttachments(IList<IProjectFile> files)
        {
            if (files.Count == 0)
            {
                this.IsDirty = false;
                return;
            }

            this.Attachments.Clear();

            foreach(var file in files)
            {
                var pf = file as ProjectFile;
                if (pf != null)
                {
                    this.Attachments.Add(pf);
                }
            }

            this.IsDirty = true;
        }

        public void AddAttachments(IList<IProjectFile> files)
        {
            if (files.Count == 0)
            {
                this.IsDirty = false;

                return;
            }

            foreach (var file in files)
            {
                var pf = file as ProjectFile;
                if (pf != null)
                {
                    this.Attachments.Add(pf);
                }
            }

            this.IsDirty = true;
        }

        public IEnumerable<Tuple<string, object>> GetExportableInformation()
        {
            foreach(var prop in this.GetType().GetProperties())
            {
                if (prop is null) continue;
                var canExport = prop.GetCustomAttribute<ExportAttribute>()?.CanExport ?? false;

                if (canExport)
                {
                    string name = prop.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? prop.Name;

                    yield return Tuple.Create(name, prop.GetValue(this)!);
                }
            }
        }
    }
}
