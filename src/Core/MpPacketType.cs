namespace Crawlspace2MP
{
    /// <summary>Stable byte identifiers for the multiplayer wire protocol. 24, 27, 29 to 32 and 41 were used up to 2.0.0.</summary>
    internal static class MpPacketType
    {
        internal const byte PlayerPosition = 1;
        internal const byte Flashlight = 2;
        internal const byte SceneChange = 3;
        internal const byte NightSelected = 4;
        internal const byte TvSync = 5;
        internal const byte PaintingSync = 6;
        internal const byte PaintingFlash = 7;
        internal const byte MonsterSync = 8;
        internal const byte JeffFlash = 9;
        internal const byte BatterySync = 10;
        internal const byte PaintingEntity = 11;
        internal const byte PuzzleInit = 12;
        internal const byte PuzzleComplete = 13;
        internal const byte PuzzleBlock = 14;
        internal const byte ClownHonk = 15;
        internal const byte VentSound = 16;
        internal const byte ClownState = 25;
        internal const byte ClownAttack = 26;
        internal const byte VentDoor = 28;
        internal const byte EndProgress = 40;
        internal const byte InteractionLock = 17;
        internal const byte ExitDoorProgress = 18;
        internal const byte CrankSync = 19;
        internal const byte DeathGhost = 20;
        internal const byte VersionCheck = 21;
        internal const byte Ping = 22;
        internal const byte Pong = 23;
        internal const byte TargetedKill = 42;
        internal const byte EntityVisibilityReport = 43;
        internal const byte EntityVisibilitySnapshot = 44;
        internal const byte ModifierSettings = 45;
        internal const byte HenryState = 46;
        internal const byte GauntletRestart = 47;
        internal const byte ReadyRequest = 48;
        internal const byte ReadyStatus = 49;
        internal const byte ReadyNightStart = 50;
        internal const byte ExitDoorTransition = 51;
        internal const byte GameModeData = 52;
        internal const byte ColorRequest = 54;
        internal const byte PlayerColors = 55;
        /// <summary>Only used between two devices that were started for the automatic test.</summary>
        internal const byte AutoTest = 53;

        internal static bool RequiresHostAuthority(byte packetType)
        {
            switch (packetType)
            {
                case MpPacketType.NightSelected:
                case MpPacketType.TvSync:
                case MpPacketType.PaintingSync:
                case MpPacketType.MonsterSync:
                case MpPacketType.PaintingEntity:
                case MpPacketType.PuzzleInit:
                case MpPacketType.ClownState:
                case MpPacketType.ClownAttack:
                case MpPacketType.TargetedKill:
                case MpPacketType.EndProgress:
                case MpPacketType.EntityVisibilitySnapshot:
                case MpPacketType.GauntletRestart:
                case MpPacketType.ReadyStatus:
                case MpPacketType.PlayerColors:
                case MpPacketType.ReadyNightStart:
                case MpPacketType.ExitDoorTransition:
                    return true;
                default:
                    return false;
            }
        }
    }
}
