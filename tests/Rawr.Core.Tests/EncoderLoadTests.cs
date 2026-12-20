using Rawr.Core.Diagnostics;
using Xunit;

namespace Rawr.Core.Tests;

public sealed class EncoderLoadTests
{
    [Fact]
    public void Busiest_AddsProgramsPerEngine_AndTakesTheBusiestEncoder()
    {
        var load = EncoderLoad.Busiest(
        [
            ("pid_1_luid_0x0_0x1_phys_0_eng_4_engtype_VideoEncode", 20),
            ("pid_2_luid_0x0_0x1_phys_0_eng_4_engtype_VideoEncode", 15),
            ("pid_1_luid_0x0_0x1_phys_0_eng_5_engtype_Video Codec 0", 10),
            ("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_VideoDecode", 90),
            ("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 80),
        ]);

        Assert.Equal(35, load);
        Assert.Null(EncoderLoad.Busiest([("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 80)]));
    }
}
