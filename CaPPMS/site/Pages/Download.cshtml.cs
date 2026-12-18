using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using CaPPMS.Data;
using System.IO;

namespace CaPPMS.Pages
{
    [Authorize]
    public class DownloadModel : PageModel
    {
        ProjectManagerService projectManager;

        public DownloadModel([FromServices] ProjectManagerService projectManager)
        {
            this.projectManager = projectManager;
        }

        public async Task<IActionResult> OnGet()
        {
            if (!HttpContext.Request.Path.HasValue)
            {
                return NotFound();
            }

            var fileLocation = HttpContext.Request.Path.Value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Last();

            if (string.IsNullOrEmpty(fileLocation))
            {
                return NotFound();
            }

            Stream? data = await GetData(fileLocation);
            if (data == null)
            {
                return NotFound();
            }

            return File(data, "application/force-download", GetFileName(fileLocation));
        }

        private string GetFileName(string fileLocation)
        {
            if (fileLocation.IndexOf(LocalProjectFilesManager.Delimiter) > 0)
            {
                return fileLocation.Substring(fileLocation.IndexOf(LocalProjectFilesManager.Delimiter) + LocalProjectFilesManager.Delimiter.Length);
            }

            return fileLocation;
        }

        private async Task<Stream?> GetData(string fileLocation)
        {
            return await projectManager.FileManager.ReadAsync(fileLocation);
        }
    }
}
