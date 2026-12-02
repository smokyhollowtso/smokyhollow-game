using FSO.Common.Enum;
using FSO.Server.Api.Core.Utils;
using FSO.Server.Common;
using FSO.Server.Database.DA.Avatars;
using FSO.Server.Database.DA.Roommates;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security;

namespace FSO.Server.Api.Core.Controllers
{
    /// <summary>
    /// Smoky Hollow "kinfolk" dashboard: players move a placeholder relative onto their lot as a
    /// roommate. Relatives never log in; they only count as roommates (which raises the lot's
    /// item limit). Each one is a copy of a template Sim made in Create-a-Sim on a spare account.
    ///
    ///   GET  userapi/sh/relatives        -> what's for sale + the player's Sims and their lots
    ///   POST userapi/sh/relatives/buy    -> form fields: avatar_id, relative
    ///
    /// Both need the player's login token (from userapi/oauth/token) as "Authorization: Bearer ...".
    /// </summary>
    [Route("userapi/sh/relatives")]
    [ApiController]
    public class SHRelativesController : ControllerBase
    {
        // What's for sale. "Template" is the exact name of the Sim made in Create-a-Sim; copies get
        // that Sim's look and bio. Change prices here.
        public static readonly SHRelative[] Relatives =
        {
            new SHRelative { Template = "Papaw Harlan", Price = 30000 },
            new SHRelative { Template = "Granny Bess",  Price = 30000 },
            new SHRelative { Template = "Cousin Edgar", Price = 30000 },
        };

        // Real roommates + relatives on one lot may not go past this.
        public const int MaxRoommates = 8;
        // Shows up in the money log (fso_transactions) as this reason code.
        private const short TransactionReason = 31;
        private const int MaxNameLength = 24;

        private static readonly object BuyLock = new object();

        [HttpGet]
        public IActionResult Get()
        {
            var api = Api.INSTANCE;
            JWTUserOrNull(api, out var user);
            if (user == null) return ApiResponse.Json(HttpStatusCode.Unauthorized, new { error = "Please log in again." });

            using (var da = api.DAFactory.Get())
            {
                var templates = FindTemplates(da);
                var sims = new List<object>();
                foreach (var ava in da.Avatars.GetByUserId(user.UserID))
                {
                    var lot = FindLot(da, ava.avatar_id, out var roomies);
                    sims.Add(new
                    {
                        avatar_id = ava.avatar_id,
                        name = ava.name,
                        budget = ava.budget,
                        lot = (lot == null) ? null : new
                        {
                            lot_id = lot.lot_id,
                            name = lot.name,
                            roommates = roomies,
                            max_roommates = MaxRoommates,
                            community = lot.category == LotCategory.community
                        }
                    });
                }
                return ApiResponse.Json(HttpStatusCode.OK, new
                {
                    relatives = Relatives.Select(r => new
                    {
                        name = r.Template,
                        price = r.Price,
                        bio = templates.TryGetValue(r.Template, out var t) ? t.description : "",
                        available = templates.ContainsKey(r.Template)
                    }),
                    sims = sims
                });
            }
        }

        [HttpPost("buy")]
        public IActionResult Buy([FromForm] SHRelativeBuyRequest req)
        {
            var api = Api.INSTANCE;
            JWTUserOrNull(api, out var user);
            if (user == null) return Fail(HttpStatusCode.Unauthorized, "Please log in again.");
            if (req == null) return Fail(HttpStatusCode.BadRequest, "Pick a Sim and a relative.");

            var rel = Relatives.FirstOrDefault(r => r.Template == req.relative);
            if (rel == null) return Fail(HttpStatusCode.BadRequest, "That relative isn't available.");

            // One purchase at a time, so two clicks can't both slip under the roommate cap.
            lock (BuyLock)
            {
                using (var da = api.DAFactory.Get())
                {
                    var buyer = da.Avatars.Get(req.avatar_id);
                    if (buyer == null || buyer.user_id != user.UserID) return Fail(HttpStatusCode.Forbidden, "That isn't one of your Sims.");

                    var lot = FindLot(da, buyer.avatar_id, out var roomies);
                    if (lot == null) return Fail(HttpStatusCode.BadRequest, buyer.name + " doesn't own or room on a lot yet.");
                    if (lot.category == LotCategory.community) return Fail(HttpStatusCode.BadRequest, "Relatives can't move onto community lots.");
                    if (roomies >= MaxRoommates) return Fail(HttpStatusCode.BadRequest, lot.name + " already has " + MaxRoommates + " roommates.");
                    if (buyer.budget < rel.Price) return Fail(HttpStatusCode.BadRequest, buyer.name + " needs §" + rel.Price.ToString("N0") + " for that.");

                    var templates = FindTemplates(da);
                    if (!templates.TryGetValue(rel.Template, out var template)) return Fail(HttpStatusCode.BadRequest, "That relative isn't available right now.");

                    var newName = FreeName(da, buyer.shard_id, rel.Template);
                    if (newName == null) return Fail(HttpStatusCode.BadRequest, "Too many of that relative already. Try another.");

                    uint newId = 0;
                    string failWhy = "money transfer failed";
                    var result = da.Avatars.Transaction(buyer.avatar_id, uint.MaxValue, rel.Price, TransactionReason, () =>
                    {
                      try
                      {
                        // runs inside the money transaction: if anything here fails, the money comes back.
                        if (da.Avatars.GetBudget(buyer.avatar_id) < 0) { failWhy = "budget went below zero"; return false; }
                        newId = da.Avatars.Create(new DbAvatar
                        {
                            shard_id = buyer.shard_id,
                            user_id = template.user_id, // owned by the spare account, so nobody can log in as them
                            name = newName,
                            gender = template.gender,
                            date = Epoch.Now,
                            skin_tone = template.skin_tone,
                            head = template.head,
                            body = template.body,
                            body_swimwear = template.body_swimwear,
                            body_sleepwear = template.body_sleepwear,
                            description = template.description,
                            budget = 0,
                            moderation_level = 0
                        });
                        if (newId == 0) { failWhy = "creating the Sim returned no id"; return false; }
                        var added = da.Roommates.Create(new DbRoommate
                        {
                            avatar_id = newId,
                            lot_id = lot.lot_id,
                            permissions_level = 0,
                            is_pending = 0
                        });
                        if (!added) failWhy = "adding the roommate row failed";
                        return added;
                      }
                      catch (Exception ex)
                      {
                        failWhy = ex.GetType().Name + ": " + ex.Message;
                        return false;
                      }
                    });

                    if (!result.success) Console.WriteLine($"[Relatives] FAILED for {buyer.name} ({rel.Template} -> {lot.name}): {failWhy}");
                    if (!result.success) return Fail(HttpStatusCode.InternalServerError, "Something went wrong and nothing was charged. Try again in a minute.");

                    Console.WriteLine($"[Relatives] {buyer.name} moved {newName} onto {lot.name} for §{rel.Price}");
                    return ApiResponse.Json(HttpStatusCode.OK, new
                    {
                        ok = true,
                        name = newName,
                        lot = lot.name,
                        budget = da.Avatars.GetBudget(buyer.avatar_id),
                        roommates = roomies + 1,
                        message = newName + " moved onto " + lot.name + ". The extra item room shows the next time the lot opens."
                    });
                }
            }
        }

        private static IActionResult Fail(HttpStatusCode code, string message)
        {
            return ApiResponse.Json(code, new { ok = false, error = message });
        }

        private void JWTUserOrNull(Api api, out FSO.Server.Servers.Api.JsonWebToken.JWTUser user)
        {
            try { user = api.RequireAuthentication(Request); }
            catch (SecurityException) { user = null; }
            catch (Exception) { user = null; }
        }

        /// <summary>The lot this Sim owns or rooms on (not pending), and how many roommates it has.</summary>
        private static FSO.Server.Database.DA.Lots.DbLot FindLot(FSO.Server.Database.DA.IDA da, uint avatar_id, out int roommates)
        {
            roommates = 0;
            var link = da.Roommates.GetAvatarsLots(avatar_id).FirstOrDefault(r => r.is_pending == 0);
            if (link == null) return null;
            var lot = da.Lots.Get(link.lot_id);
            if (lot == null) return null;
            roommates = da.Roommates.GetLotRoommates(lot.lot_id).Count(r => r.is_pending == 0);
            return lot;
        }

        /// <summary>The template Sims: the oldest Sim with each exact name (copies always get a suffix).</summary>
        private static Dictionary<string, DbAvatar> FindTemplates(FSO.Server.Database.DA.IDA da)
        {
            var result = new Dictionary<string, DbAvatar>();
            foreach (var rel in Relatives)
            {
                var shards = da.Shards.All();
                foreach (var shard in shards)
                {
                    var found = da.Avatars.SearchExact(shard.shard_id, rel.Template, 10)
                        .Where(a => a.name == rel.Template).OrderBy(a => a.avatar_id).FirstOrDefault();
                    if (found != null)
                    {
                        result[rel.Template] = da.Avatars.Get(found.avatar_id);
                        break;
                    }
                }
            }
            return result;
        }

        private static readonly string[] Roman = { "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X",
            "XI", "XII", "XIII", "XIV", "XV", "XVI", "XVII", "XVIII", "XIX", "XX" };

        /// <summary>"Granny Bess II", "Granny Bess III", ... - letters and spaces only, like any Sim name.</summary>
        private static string FreeName(FSO.Server.Database.DA.IDA da, int shard_id, string template)
        {
            foreach (var suffix in Roman)
            {
                var candidate = template + " " + suffix;
                if (candidate.Length > MaxNameLength) return null;
                if (!da.Avatars.SearchExact(shard_id, candidate, 1).Any(a => a.name == candidate)) return candidate;
            }
            return null;
        }
    }

    public class SHRelative
    {
        public string Template { get; set; }
        public int Price { get; set; }
    }

    public class SHRelativeBuyRequest
    {
        public uint avatar_id { get; set; }
        public string relative { get; set; }
    }
}
