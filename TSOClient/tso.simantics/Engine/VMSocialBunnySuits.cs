using FSO.Content.Framework;
using FSO.SimAntics.Model;
using FSO.Vitaboy;

namespace FSO.SimAntics.Engine
{
    /// <summary>
    /// "Social Smoky" costume (was the Social Bunny), assembled from stock outfit content (black bear
    /// suit body + bear head). Mirrors
    /// VMSuitProvider's JobOutfits registration.
    /// </summary>
    public static class VMSocialBunnySuits
    {
        // Smoky Hollow: "Social Smoky" wears the stock black bear costume (body + bear head), no extras.
        private const string BodyOutfitName = "fab920_bears.oft";
        private const string HeadOutfitName = "fah927_bears.oft";

        public static VMOutfitReference GetBodyOutfit()
        {
            return new VMOutfitReference(BodyOutfitName);
        }

        public static VMOutfitReference GetHeadOutfit()
        {
            return new VMOutfitReference(HeadOutfitName);
        }

        /// <summary>
        /// Applies the full bunny costume. Decorations go in the marshalled Decoration slots (by
        /// content id) so they survive save/load and reach late joiners; the direct
        /// Avatar.Decoration* sets cover clients that witness the spawn live.
        /// </summary>
        public static void ApplyBunnyCostume(VMAvatar bunny)
        {
            // Smoky Hollow: the "bears" costume follows skin tone - light is a white bear, medium brown,
            // dark the black bear. Smoky is a black bear, so always dark.
            bunny.SkinTone = AppearanceType.Dark;
            bunny.BodyOutfit = GetBodyOutfit();
            bunny.HeadOutfit = GetHeadOutfit();

            // No ears/tail/slippers on the bear; clear any left over from the old bunny costume.
            bunny.Decoration.Head = 0;
            bunny.Decoration.Shoes = 0;
            bunny.Decoration.Tail = 0;

            if (!VMEntity.UseWorld || bunny.Avatar == null) return;

            bunny.Avatar.DecorationHead = null;
            bunny.Avatar.DecorationShoes = null;
            bunny.Avatar.DecorationTail = null;
        }

        private static ulong ResolveOutfitID(string name)
        {
            var provider = Content.Content.Get().AvatarOutfits as TSOAvatarContentProvider<Outfit>;
            if (provider?.FAR?.EntriesByName != null
                && provider.FAR.EntriesByName.TryGetValue(name, out var entry))
            {
                return entry.ID;
            }
            return 0;
        }
    }
}
