using FSO.Server.Api.Core.Utils;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Text.RegularExpressions;

namespace FSO.Server.Api.Core.Controllers
{
    /// <summary>
    /// Smoky Hollow dashboard, "My Sims" tab: the signed-in player's own Sims, each with money,
    /// properties (owned and roomed on) and inventory. Read-only; nothing here changes the game.
    ///
    ///   GET userapi/sh/account   (needs the login token as "Authorization: Bearer ...")
    ///
    /// Only the account in the token is ever shown, so nobody can look at someone else's Sims.
    /// </summary>
    [Route("userapi/sh/account")]
    [ApiController]
    public class SHAccountController : ControllerBase
    {
        [HttpGet]
        public IActionResult Get()
        {
            var api = Api.INSTANCE;
            FSO.Server.Servers.Api.JsonWebToken.JWTUser user;
            try { user = api.RequireAuthentication(Request); }
            catch (SecurityException) { user = null; }
            catch (Exception) { user = null; }
            if (user == null) return ApiResponse.Json(HttpStatusCode.Unauthorized, new { error = "Please log in again." });

            var names = ObjectNames.Value;
            using (var da = api.DAFactory.Get())
            {
                var sims = new List<object>();
                foreach (var ava in da.Avatars.GetByUserId(user.UserID).OrderBy(a => a.avatar_id))
                {
                    // properties: the lot this Sim owns, plus any lot they room on
                    var props = new List<object>();
                    var seen = new HashSet<int>();
                    foreach (var link in da.Roommates.GetAvatarsLots(ava.avatar_id).Where(r => r.is_pending == 0))
                    {
                        var lot = da.Lots.Get(link.lot_id);
                        if (lot == null || !seen.Add(lot.lot_id)) continue;
                        var roomies = da.Roommates.GetLotRoommates(lot.lot_id).Count(r => r.is_pending == 0);
                        props.Add(new
                        {
                            name = lot.name,
                            role = (lot.owner_id == ava.avatar_id) ? "Owner" : "Roommate",
                            category = CategoryName(lot.category.ToString()),
                            roommates = roomies
                        });
                    }

                    // inventory: owned objects that aren't placed on a lot, grouped by item
                    var owned = da.Objects.GetByAvatarId(ava.avatar_id);
                    var inv = owned.Where(o => o.lot_id == null)
                        .GroupBy(o => o.type)
                        .Select(g => new { name = NameFor(names, g.Key), count = g.Count() })
                        .OrderBy(i => i.name, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    sims.Add(new
                    {
                        name = ava.name,
                        money = ava.budget,
                        properties = props,
                        inventory = inv,
                        placed = owned.Count(o => o.lot_id != null)
                    });
                }
                return ApiResponse.Json(HttpStatusCode.OK, new { sims = sims });
            }
        }

        private static string CategoryName(string cat)
        {
            switch (cat)
            {
                case "none": return "Residence";
                case "money": return "Money";
                case "offbeat": return "Offbeat";
                case "romance": return "Romance";
                case "services": return "Services";
                case "shopping": return "Store";
                case "skills": return "Skill";
                case "welcome": return "Welcome";
                case "games": return "Games";
                case "entertainment": return "Entertainment";
                case "residence": return "Residence";
                case "community": return "Community";
                default: return cat;
            }
        }

        private static string NameFor(Dictionary<uint, string> names, uint guid)
        {
            return names.TryGetValue(guid, out var n) ? n : "Rare item";
        }

        // Smoky Hollow rares are never in a catalog, so name them here.
        private static readonly Dictionary<uint, string> Rares = new Dictionary<uint, string>
        {
            { 0x94A588C4, "Workshop Elf" },
            { 0xFC1A0891, "Old World Father Christmas" },
            { 0x58D2027E, "Santa's Gift Delivery" },
            { 0xC95666DA, "Santa's Sleigh" },
            { 0xF946D29F, "Grand Lodge Christmas Tree" },
            { 0x64464371, "Giant Waving Santa" },
            { 0x78E25D48, "Giant Frosty Friend" },
            { 0xE56D8F2E, "Towering Waving Santa" },
            { 0x23318F26, "Towering Frosty Friend" },
        };

        /// <summary>Item names from EA's buy catalog and Smoky Hollow's catalog_downloads.xml, read once.</summary>
        private static readonly Lazy<Dictionary<uint, string>> ObjectNames = new Lazy<Dictionary<uint, string>>(() =>
        {
            var result = new Dictionary<uint, string>(Rares);
            var baseDir = AppContext.BaseDirectory;
            var files = new[]
            {
                Path.Combine(baseDir, "..", "game", "TSOClient", "packingslips", "catalog.xml"),
                Path.Combine(baseDir, "Content", "Objects", "catalog_downloads.xml"),
            };
            var tag = new Regex("<P\\s[^>]*>", RegexOptions.IgnoreCase);
            var gAttr = new Regex("\\bg=\"(?:0x)?([0-9A-Fa-f]+)\"");
            var nAttr = new Regex("\\bn=\"([^\"]*)\"");
            foreach (var f in files)
            {
                try
                {
                    if (!System.IO.File.Exists(f)) { Console.WriteLine("[Account] catalog not found: " + f); continue; }
                    foreach (Match m in tag.Matches(System.IO.File.ReadAllText(f)))
                    {
                        var g = gAttr.Match(m.Value); var n = nAttr.Match(m.Value);
                        if (!g.Success || !n.Success) continue;
                        if (uint.TryParse(g.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var guid))
                            result[guid] = System.Net.WebUtility.HtmlDecode(n.Groups[1].Value);
                    }
                }
                catch (Exception e) { Console.WriteLine("[Account] could not read " + f + ": " + e.Message); }
            }
            foreach (var r in Rares) result[r.Key] = r.Value;
            return result;
        });
    }
}
