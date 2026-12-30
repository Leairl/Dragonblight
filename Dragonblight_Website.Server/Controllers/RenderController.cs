using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Dragonblight_Website.Server.Controllers;

//Characters' pictures as WebP: Blizzard's address under /api/Render, with .webp for its .png. Only used as an image's address
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/Render")]
public class RenderController(CharacterPictures pictures) : ControllerBase
{
    [HttpGet("{**path}")]
    public async Task<IActionResult> Get(string path)
    {
        var address = CharacterPictures.Address(path);
        CharacterPictures.Picture? picture = null;
        if (address != null)
        {
            picture = await pictures.Get(address);
        }
        if (picture == null)
        {
            Response.Headers.CacheControl = "no-store";
            return NotFound();
        }
        Response.Headers.CacheControl = "public, max-age=" + (int)CharacterPictures.Fresh.TotalSeconds;
        EntityTagHeaderValue? tag = null;
        if (picture.Tag != null && EntityTagHeaderValue.TryParse(picture.Tag, out var parsed))
        {
            tag = parsed;
        }
        return File(picture.Bytes, "image/webp", null, tag!);
    }
}
