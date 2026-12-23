using Crateside.Core.Art;

namespace Crateside.Tests.Art;

public sealed class UploadPictureTests
{
    [Fact]
    public void The_square_music_art_is_picked_over_the_video_thumbnail()
    {
        const string metadata = """
            {"thumbnail":"video","thumbnails":[
              {"url":"small","width":226,"height":226},
              {"url":"art","width":544,"height":544},
              {"url":"video","width":1920,"height":1080},
              {"url":"unsized"}]}
            """;

        Assert.Equal("art", UploadPicture.Pick(metadata));
    }

    [Fact]
    public void An_upload_with_no_square_picture_gives_its_video_thumbnail()
    {
        const string metadata = """
            {"thumbnail":"video","thumbnails":[{"url":"video","width":1280,"height":720}]}
            """;

        Assert.Equal("video", UploadPicture.Pick(metadata));
    }
}
