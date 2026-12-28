using System;
using System.Globalization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Streaming;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Configuration;
using Moq;
using Xunit;
using IConfigurationManager = MediaBrowser.Common.Configuration.IConfigurationManager;

namespace Jellyfin.Controller.Tests.MediaEncoding;

public class EncodingHelperHlsCommandLineTests
{
    // tfdt is unsigned, so fMP4 audio must not start below zero. The timeline itself must not move either: a run from the
    // start has to line up with one restarted at a later segment. MPEG-TS has no tfdt and needs no filter.
    [Theory]
    [InlineData("mp4", "copy", 0L, false, true)]
    [InlineData("mp4", "libfdk_aac", 0L, false, true)]
    [InlineData("mp4", "copy", 185_000_000L, false, true)]
    [InlineData("mp4", "copy", 0L, true, true)]
    [InlineData("ts", "copy", 0L, false, false)]
    [InlineData("ts", "libfdk_aac", 185_000_000L, false, false)]
    [InlineData("", "copy", 0L, false, false)]
    public void GetHlsVideoCommandLine_StartsAudioAtZeroOnlyForFmp4(
        string segmentContainer,
        string audioCodec,
        long startTimeTicks,
        bool isEventPlaylist,
        bool expectFilter)
    {
        using var state = CreateState(segmentContainer, audioCodec, startTimeTicks);

        var args = CreateHelper().GetHlsVideoCommandLine(state, new EncodingOptions(), "/transcodes/test.m3u8", 3, isEventPlaylist);

        var filter = expectFilter ? " -bsf:a noise=drop='gt(pts\\,nopts)*lt(pts\\,0)*lte(pts+d\\,0)',setts=pts='if(gt(TS\\,NOPTS)\\,max(TS\\,0)\\,TS)':dts='if(gt(TS\\,NOPTS)\\,max(TS\\,0)\\,TS)'" : string.Empty;
        Assert.Contains(" -codec:a:0 " + audioCodec + filter + " -", args, StringComparison.Ordinal);
        Assert.Contains(" -copyts -avoid_negative_ts disabled ", args, StringComparison.Ordinal);
    }

    private static EncodingHelper CreateHelper()
    {
        var encoder = new Mock<IMediaEncoder>();
        encoder.Setup(e => e.GetTimeParameter(It.IsAny<long>()))
            .Returns((long ticks) => TimeSpan.FromTicks(ticks).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture));
        encoder.Setup(e => e.GetInputPathArgument(It.IsAny<EncodingJobInfo>())).Returns("file:\"/media/test.mkv\"");
        encoder.SetupGet(e => e.EncoderVersion).Returns(new Version(8, 1, 3));

        return new EncodingHelper(
            Mock.Of<IApplicationPaths>(),
            encoder.Object,
            Mock.Of<ISubtitleEncoder>(),
            Mock.Of<IConfiguration>(),
            Mock.Of<IConfigurationManager>(),
            Mock.Of<IPathManager>());
    }

    private static StreamState CreateState(string segmentContainer, string audioCodec, long startTimeTicks)
    {
        var video = new MediaStream { Index = 0, Type = MediaStreamType.Video, Codec = "h264", NalLengthSize = "4" };
        var audio = new MediaStream { Index = 1, Type = MediaStreamType.Audio, Codec = "opus", Channels = 2 };

        return new StreamState(Mock.Of<IMediaSourceManager>(), TranscodingJobType.Hls, Mock.Of<ITranscodeManager>())
        {
            Request = new VideoRequestDto { SegmentContainer = segmentContainer, SegmentLength = 6, StartTimeTicks = startTimeTicks },
            MediaSource = new MediaSourceInfo { Id = "test", Container = "mkv", MediaStreams = [video, audio] },
            InputContainer = "mkv",
            RunTimeTicks = TimeSpan.FromMinutes(10).Ticks,
            VideoStream = video,
            AudioStream = audio,
            OutputVideoCodec = "copy",
            OutputAudioCodec = audioCodec
        };
    }
}
