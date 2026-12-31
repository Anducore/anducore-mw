using MediaWorks.Services;

namespace MediaWorks.Tests;

public class RemoteCredentialsTests
{
    [Fact]
    public void PackUnpack_Roundtrip()
    {
        var spec = new RemoteCredentials.Spec("sftp", "nas.local", 22,
            "andre", "s3nh@ f0rte!", true);
        var packed = RemoteCredentials.Pack(spec);
        var back = RemoteCredentials.Unpack(packed);
        Assert.NotNull(back);
        Assert.Equal(spec, back);
        Assert.DoesNotContain("s3nh@", packed); // senha nunca em claro
    }

    [Fact]
    public void Unpack_NullOrInvalid_ReturnsNull()
    {
        Assert.Null(RemoteCredentials.Unpack(null));
        Assert.Null(RemoteCredentials.Unpack("not-json"));
        Assert.Null(RemoteCredentials.Unpack("{}"));
    }
}
