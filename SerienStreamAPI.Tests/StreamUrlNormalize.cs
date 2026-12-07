using SerienStreamAPI.Client;

namespace SerienStreamAPI.Tests;

public class StreamUrlNormalize
{
    [Test]
    public void extracts_mu_nested_m3u8_from_voe_beacon()
    {
        const string beacon =
            "https://analytics.example/track?fn=uHD.mkv&tv=4.0.17&vb=1&mu=" +
            "https%3A%2F%2Fugc-cdn-caching-n3nwk7o8z9vtcwgtrk.cloudwindow-route.com" +
            "%2Fengine%2Fhls2-c%2F01%2F16801%2Fvgofh7zfzdcm_%2Cn%2C.urlset%2Fmaster.m3u8" +
            "%3Ft%3Dabc%26s%3D1&pd=1&pdr=https%3A%2F%2Fvoe.sx%2F";

        string normalized = DownloadClient.NormalizeStreamUrl(beacon);

        Assert.That(normalized, Does.StartWith("https://ugc-cdn-caching-"));
        Assert.That(normalized, Does.Contain("master.m3u8"));
        Assert.That(normalized, Does.Not.Contain("uHD.mkv"));
        Assert.That(DownloadClient.IsDirectMediaUrl(beacon), Is.True);
    }

    [Test]
    public void keeps_real_master_m3u8_unchanged()
    {
        const string url =
            "https://cdn.example.com/engine/hls2/01/1/x_,n,.urlset/master.m3u8?t=1&s=2";

        Assert.That(DownloadClient.NormalizeStreamUrl(url), Is.EqualTo(url));
        Assert.That(DownloadClient.IsDirectMediaUrl(url), Is.True);
    }

    [Test]
    public void hoster_html_is_not_direct_media()
    {
        Assert.That(DownloadClient.IsDirectMediaUrl("https://voe.sx/e/abc123"), Is.False);
    }
}
