using System;
using UnityEngine;

namespace Fyp.Development.Story
{
    [Serializable]
    public sealed class StoryPage
    {
        public string title;
        [TextArea(2, 6)] public string narration;
        public Texture2D image;
        [Tooltip("Paper colour sampled from the illustration's edges (alpha 0 = use the book default).")] public Color paper = new Color(0f, 0f, 0f, 0f);
    }

    /// <summary>One narrative beat. Content only: triggers and rules live in StoryDirector.</summary>
    [Serializable]
    public sealed class StoryEvent
    {
        public string id;
        public string speaker = StoryScript.Guardian;
        [TextArea(2, 5)] public string[] lines;
        [Tooltip("Optional fixed camera pose held during the dialogue.")] public Transform poseDuring;
        [Tooltip("Optional point the camera turns toward (from the player's view) during the dialogue.")] public Transform lookDuring;
        [Tooltip("Optional point the camera turns and zooms toward after the last line.")] public Transform lookAfter;
        [Tooltip("End with the gameplay camera behind the player, facing lookAfter (guides the player toward it).")] public bool faceLookAfter;
    }

    /// <summary>All narrative text in one place so it can be edited without touching gameplay logic.</summary>
    public static class StoryScript
    {
        public const string Guardian = "Ancient Tree";
        public const string Theme = "Every call finds its way home.";

        public const string Opening = "Opening";
        public const string A_Sanctuary = "A_Sanctuary";
        public const string B_Ruin1Arrival = "B_Ruin1Arrival";
        public const string C_Ruin1Complete = "C_Ruin1Complete";
        public const string D_Ruin2Arrival = "D_Ruin2Arrival";
        public const string E_FarmArrival = "E_FarmArrival";
        public const string F_Ruin2Complete = "F_Ruin2Complete";
        public const string G_FinalPortal = "G_FinalPortal";
        public const string H_Ending = "H_Ending";
        // Ruin III (optional trial). The Magic Book reading is replayable; the arrival and completion play once.
        public const string I_Ruin3Arrival = "I_Ruin3Arrival";
        public const string I_Ruin3MagicBook = "I_Ruin3MagicBook";
        public const string J_Ruin3Complete = "J_Ruin3Complete";
        // Ruin III Phase 4: the Blessing of the Ancient Tree (once), before and after the golden transformation.
        public const string K_Blessing = "K_Blessing";
        public const string K_BlessingGranted = "K_BlessingGranted";
        public const string MagicBook = "Magic Book";

        public static class Objectives
        {
            public const string FindSanctuary = "Find the Central Sanctuary.";
            public const string TravelSkyward = "Travel to the Skyward Ruins.";
            public const string ReadSpellbook = "Read the Ancient Spellbook.";
            public const string Bridge = "Complete the bridge activities.";
            public const string MagicLeap = "Complete the Magic Leap.";
            public const string CollectCalling = "Collect the Fragment of Calling.";
            public const string ReturnHub = "Return to the Main Hub.";
            public const string TravelTidewell = "Travel to the Tidewell Ruins.";
            public const string StudyChamber = "Study the Ritual Chamber.";
            public const string InspectMagicBook = "Inspect the Magic Book.";
            public const string LearnBridge = "Learn how the bridge spell works.";
            public const string CastBridge = "Cast the spell to restore the bridge.";
            public const string CrossBridge = "Cross the restored bridge.";
            public const string LearnJump = "Learn how the magic jump works.";
            public const string CastJump = "Cast the magic jump spell.";
            public const string LearnReturning = "Learn how the returning spell works.";
            public const string RestoreStaffs = "Restore all four magical staffs.";
            public const string LearnHarvest = "Learn how the harvest spell works.";
            public const string UseConsole = "Use the Harvest Console.";
            public const string HarvestRow2 = "Harvest Row 2.";
            public const string HarvestRow3 = "Harvest Row 3.";
            public const string RestoreStaff = "Restore the magical staff.";
            public const string EnterFarm = "Enter the Magical Farm.";
            public const string Harvest = "Complete the magical harvest.";
            public const string ReturnChamber = "Return to the Ritual Chamber.";
            public const string CollectReturning = "Collect the Fragment of Returning Magic.";
            public const string ReturnSanctuary = "Return to the Central Sanctuary.";
            public const string RestorePortal = "Restore the Broken Portal.";
            public const string Explore = "Explore the Woodland freely.";
            public const string VisitRuin3 = "Optional: Visit Ruin III.";
            public const string WriteAwakeningSpell = "Write your own awakening spell.";
            public const string RestoreLibrary = "Restore the Ancient Library.";
            public const string ReturnTree = "Return to the Ancient Tree.";
            public const string ReceiveBlessing = "Receive the Guardian's Blessing.";
        }

        public static StoryPage[] DefaultPages() => new[]
        {
            new StoryPage { title = "A World of Magic", narration = "Long ago, magic flowed freely through the Woodland, connecting every corner of the world." },
            new StoryPage { title = "The Heart of the Woodland", narration = "At its heart stood an ancient portal, sustained by two magical forces: the power of calling, and the power of returning." },
            new StoryPage { title = "The Broken Balance", narration = "But one day, the balance was lost. The portal shattered, scattering its magic across the forgotten ruins." },
            new StoryPage { title = "The Sleeping Guardian", narration = "The ancient guardian fell silent. The forgotten ruins stood waiting, their magic locked away until someone could understand their secrets." },
            new StoryPage { title = "A New Beginning", narration = "And now, a young apprentice has arrived. With courage, curiosity and a little understanding of magic, perhaps the Woodland can awaken once more." },
        };

        public static StoryEvent[] DefaultEvents() => new[]
        {
            new StoryEvent { id = A_Sanctuary, lines = new[] {
                "Ah... a new apprentice. It has been a long time since someone wandered into these woods.",
                "The ancient portal has lost its magic. Its two fragments now rest within the forgotten ruins.",
                "To restore it, you must understand how magic calls upon itself, how it comes to an end, and how it returns.",
                "Begin your journey at the Skyward Ruins. The Fragment of Calling awaits you there." } },
            new StoryEvent { id = B_Ruin1Arrival, lines = new[] {
                "These ancient stones once carried travellers safely across the canyon.",
                "Their magic lies dormant, waiting for someone who understands the pattern of their spells.",
                "Study the ancient spellbook, apprentice. Even the greatest magic begins with a single call." } },
            new StoryEvent { id = C_Ruin1Complete, lines = new[] {
                "Wonderful, apprentice. The first fragment has awakened.",
                "You have learned how a spell calls itself and how its base case brings those calls to an end.",
                "But calling is only half of the story. Every call must eventually return.",
                "Travel to the Tidewell Ruins. There, you will discover the remaining secrets of magic." } },
            new StoryEvent { id = D_Ruin2Arrival, lines = new[] {
                "Welcome to the Ritual Chamber.",
                "The magic within this chamber cannot be restored through calling alone.",
                "Observe what happens when each spell returns. The order of those returning actions holds the secret to restoring its power." } },
            new StoryEvent { id = E_FarmArrival, lines = new[] {
                "Magic is not only found in ancient ruins. It can bring life to even the smallest things.",
                "This garden has been waiting for someone to tend to it.",
                "Use what you have learned to harvest its crops, one recursive spell at a time." } },
            new StoryEvent { id = F_Ruin2Complete, lines = new[] {
                "Both fragments have returned. I can feel the magic flowing through the Woodland once again.",
                "You have discovered the power of calling, the importance of a stopping point, and the magic of returning.",
                "Come back to the Central Sanctuary. It is time to restore what was lost." } },
            new StoryEvent { id = G_FinalPortal, lines = new[] {
                "The two fragments are finally together again.",
                "A spell cannot continue forever, and a call cannot remain unanswered. True magic lies in the balance between them.",
                "You are ready, apprentice. Restore the ancient portal." } },
            new StoryEvent { id = H_Ending, lines = new[] {
                "Look, apprentice. The Woodland has awakened.",
                "What once seemed like complicated magic has become something you can understand, trace and control.",
                "Remember what you have learned. Even the greatest challenge can be solved through smaller steps.",
                "Your journey does not have to end here. The Woodland will always have more secrets for those who remain curious.",
                "Thank you, young apprentice." } },
            new StoryEvent { id = I_Ruin3Arrival, faceLookAfter = true, lines = new[] {
                "This library was once a sanctuary of living knowledge. But its magic has long fallen silent.",
                "Here, you must do more than follow the spells of others.",
                "Write a recursive spell of your own, and awaken the knowledge that sleeps within these crystals." } },
            new StoryEvent { id = I_Ruin3MagicBook, speaker = MagicBook, lines = new[] {
                "The crystals of this library answer only to a spell written by the one who casts it.",
                "A true recursive spell knows when to stop, moves one step closer with every call, and does its work as each call returns.",
                "Inscribe your spell at the Spell Console. The first crystal must wake first, and the fifth must wake last." } },
            new StoryEvent { id = J_Ruin3Complete, lines = new[] {
                "The library awakens once more, through a spell of your own creation.",
                "Return to me, young apprentice, and receive the blessing you have earned." } },
            new StoryEvent { id = K_Blessing, lines = new[] {
                "You have returned, young apprentice. I felt the Ancient Library awaken through a spell of your own making.",
                "Following a spell is only the first step. Writing one that knows when to stop, and returns as it should, is true mastery.",
                "Accept my blessing, Master of Recursive Magic." } },
            new StoryEvent { id = K_BlessingGranted, lines = new[] {
                "My leaves will carry this light for as long as you walk the Woodland.",
                "Go freely, apprentice. Every corner of this world is yours to explore." } },
        };
    }
}
