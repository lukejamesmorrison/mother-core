using IngameScript;
using MotherCore.Tests.Utilities;
using NUnit.Framework;
using System.Linq;
using VRage.Game.ModAPI.Ingame.Utilities;

namespace MotherCore.Tests.Tests.Unit
{
    [Category(TestCategories.LayerUnit)]
    public class ConfigurationSectionTests
    {
        static MyIni Parse(string text)
        {
            var ini = new MyIni();
            Assert.That(ini.TryParse(text), Is.True);
            return ini;
        }

        [Test]
        public void Section_Returns_Keys_And_Values_In_Configuration_Order()
        {
            var ini = Parse("[rules]\nzeta=first\nalpha=second\nmid=third\n\n[other]\nalpha=ignored");

            var section = Configuration.Section(ini, "rules");

            Assert.That(section.Keys, Is.EqualTo(new[] { "zeta", "alpha", "mid" }));
            Assert.That(section.Values.ToArray(), Is.EqualTo(new[] { "first", "second", "third" }));
        }

        [Test]
        public void Section_Is_Empty_When_The_Section_Is_Missing()
        {
            Assert.That(Configuration.Section(Parse("[general]\nname=Ship"), "rules"), Is.Empty);
        }
    }
}
