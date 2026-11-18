using IngameScript;
using NUnit.Framework;
using MotherCore.Tests.Utilities;
using MotherCore.Tests.Utilities.Factories;
using Sandbox.ModAPI.Ingame;
using System;
using System.Collections.Generic;

namespace MotherCore.Tests.Tests.Module
{
    [Category(TestCategories.LayerModule)]
    public class TerminalTests : TestBase
    {
        [TestCase(false, false, false, 0, "               2")]
        [TestCase(true, true, true, 2, "W  A  M  2")]
        [TestCase(true, false, true, 0, "W       M  2")]
        [TestCase(false, true, false, 2, "     A       2")]
        public void Indicators_Preserve_Field_Order_Spacing_And_Terminal_Only_Remote_Count(
            bool waiting, bool autopilot, bool monitoring, int remoteCount, string expectedCore)
        {
            var script = ScriptFactory().WithMother().Boot();
            var mother = script.Mother;
            var clock = mother.GetModule<Clock>();
            clock.Halt();

            if (waiting)
                clock.QueueForLater(() => { }, 100);

            mother.AutopilotEngaged = autopilot;
            var monitor = mother.GetModule<ActivityMonitor>();
            monitor.ActiveBlocks.Clear();

            if (monitoring)
                monitor.RegisterBlock(TerminalBlockFactory.Create<IMyDoor>(), b => false, b => { });

            var almanac = mother.GetModule<Almanac>();
            almanac.Records.Clear();
            almanac.Records.Add(new AlmanacRecord("one", "grid", VRageMath.Vector3D.Zero));
            almanac.Records.Add(new AlmanacRecord("two", "grid", VRageMath.Vector3D.Zero));

            var commands = mother.GetModule<CommandBus>().ConstructCommands;
            commands.Clear();
            for (int i = 0; i < remoteCount; i++)
                commands[i + 1] = new HashSet<string>();

            Assert.That(mother.GetModule<DisplayModule>().GetIndicators(), Is.EqualTo(expectedCore));
            Assert.That(mother.GetModule<Terminal>().GetIndicators(),
                Is.EqualTo(expectedCore + "  " + (remoteCount > 0 ? "R2" : "   ")));
        }

        [Test]
        public void Indicators_Still_Require_An_Almanac_In_The_Terminal()
        {
            var script = ScriptFactory().WithMother().Boot();
            var terminal = script.Mother.GetModule<Terminal>();
            script.Mother.AllModules.Remove(script.Mother.GetModuleName<Almanac>());

            Assert.Throws<NullReferenceException>(() => terminal.GetIndicators());
        }

        [Test]
        public void It_Can_Have_Highlights()
        {
            var script = ScriptFactory().WithMother().Boot();
            var terminal = script.Mother.GetModule<Terminal>();

            terminal.Highlight("Test Highlight 1");
            terminal.Highlight("Test Highlight 2");

            string terminalHighlights = terminal.GetHighlights();

            Assert.That(terminalHighlights, Is.EqualTo("Test Highlight 1\nTest Highlight 2\n"));
        }

        [Test]
        public void It_Can_Be_Cleared()
        {
            var script = ScriptFactory().WithMother().Boot();
            var terminal = script.Mother.GetModule<Terminal>();

            terminal.Print("Test Print 1");

            bool cleared = terminal.ClearConsole();
            terminal.UpdateTerminal();

            Assert.That(cleared, Is.True);
        }
    }
}
