using IngameScript;
using MotherCore.Tests.Utilities;
using NUnit.Framework;

namespace MotherCore.Tests.Tests.Unit
{
    [Category(TestCategories.LayerUnit)]
    public class PIDTests
    {
        [Test]
        public void Control_Accumulates_Integral_Using_Seconds()
        {
            var pid = new PID(0, 1, 0);

            Assert.That(pid.Control(2, 0.5), Is.EqualTo(1));
            Assert.That(pid.Control(2, 0.5), Is.EqualTo(2));
        }

        [TestCase(1d / 60d, 60d)]
        [TestCase(1d / 6d, 6d)]
        public void Control_Scales_Derivative_By_Update_Interval(double timeStep, double expected)
        {
            var pid = new PID(0, 0, 1);

            pid.Control(0, timeStep);
            Assert.That(pid.Control(1, timeStep), Is.EqualTo(expected).Within(1e-10));
        }

        [Test]
        public void Control_Uses_Last_Valid_Interval_And_Reset_Clears_State()
        {
            var pid = new PID(0, 0, 1);
            pid.Control(0, 0.5);

            Assert.That(pid.Control(1), Is.EqualTo(2));

            pid.Reset();
            Assert.That(pid.Control(1), Is.EqualTo(0));
            Assert.That(pid.Control(2), Is.EqualTo(2));
        }

        [Test]
        public void Control_Ignores_Invalid_Intervals_And_Resets_On_NaN_Error()
        {
            var pid = new PID(1, 1, 1);
            double previous = pid.Control(1, 0.5);

            Assert.That(pid.Control(2, 0), Is.EqualTo(previous));
            Assert.That(pid.Control(double.NaN, 0.5), Is.EqualTo(0));
            Assert.That(pid.Control(1, 0.5), Is.EqualTo(1.5));
        }

        [Test]
        public void SetGainScale_Scales_Output_Without_Changing_Gains()
        {
            var pid = new PID(2, 0, 0);
            pid.SetGainScale(3);

            Assert.That(pid.Control(1, 1), Is.EqualTo(6));
            Assert.That(pid.Kp, Is.EqualTo(2));
        }
    }
}
