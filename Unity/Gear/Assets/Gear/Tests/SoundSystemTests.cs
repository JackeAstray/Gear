using NUnit.Framework;
using Gear.Framework.Runtime.Sound;

namespace Gear.Tests
{
    public class SoundSystemTests
    {
        [Test]
        public void LinearToDb_HandlesSilenceAndFullVolume()
        {
            Assert.AreEqual(-80f, AudioMixerBus.LinearToDb(0f));
            Assert.AreEqual(0f, AudioMixerBus.LinearToDb(1f));
            Assert.Less(AudioMixerBus.LinearToDb(0.5f), 0f);
        }

        [Test]
        public void DbToLinear_HandlesSilenceAndFullVolume()
        {
            Assert.AreEqual(0f, AudioMixerBus.DbToLinear(-80f));
            Assert.AreEqual(1f, AudioMixerBus.DbToLinear(0f));
            Assert.Greater(AudioMixerBus.DbToLinear(-6f), 0f);
        }

        [Test]
        public void MixerHelpers_AreSafeWithoutMixer()
        {
            Assert.IsFalse(AudioMixerBus.SetBusVolume(null, AudioMixerBus.MusicVolumeParam, 1f));
            Assert.IsNull(AudioMixerBus.GetBusVolume(null, AudioMixerBus.MusicVolumeParam));
        }
    }
}
