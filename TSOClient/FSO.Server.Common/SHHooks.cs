using System;

namespace FSO.Server.Common
{
    /// <summary>
    /// Smoky Hollow: lets the web API (dashboard) tell the running town server about changes it made
    /// straight in the database. The town server fills these in when it starts; all run in one program.
    /// </summary>
    public static class SHHooks
    {
        /// <summary>A roommate was added outside the game (Kinfolk). Args: avatar_id, lot_id, lot location.</summary>
        public static Action<uint, int, uint> RoommateAdded;
    }
}
