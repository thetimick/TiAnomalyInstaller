using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class AtomicFileWriterTests
{
    [Fact]
    public async Task CancellationAfterTempWritePreservesOriginalAndCleansOwnTemp()
    {
        using var root = new TemporaryDirectory();
        var target = Path.Combine(root.Path, "data.json");
        var temp = target + ".own.tmp";
        File.WriteAllText(target, "original");
        using var cts = new CancellationTokenSource();
        var files = Substitute.For<IAtomicFileOperations>();
        files.WriteTempAsync(target, "new", cts.Token).Returns(_ => {
            File.WriteAllText(temp, "partial");
            cts.Cancel();
            return Task.FromResult(temp);
        });
        files.When(f => f.Delete(temp)).Do(_ => File.Delete(temp));
        var sut = new AtomicFileWriter(files, NullLogger<AtomicFileWriter>.Instance);
        Func<Task> write = () => sut.WriteAsync(target, "new", cts.Token);
        await write.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllText(target).Should().Be("original");
        File.Exists(temp).Should().BeFalse();
        files.DidNotReceiveWithAnyArgs().Replace(default!, default!, default!);
    }

    [Fact]
    public void RetryAfterReplaceFailureAndCleanupFailureAfterCommitAreSafe()
    {
        using var root = new TemporaryDirectory();
        var target = Path.Combine(root.Path, "data.json");
        var temp = target + ".own.tmp";
        File.WriteAllText(target, "original");
        var files = Substitute.For<IAtomicFileOperations>();
        files.WriteTemp(target, "new").Returns(_ => { File.WriteAllText(temp, "new"); return temp; });
        var attempts = 0;
        files.When(f => f.Replace(temp, target, target + ".bak")).Do(_ => {
            if (++attempts == 1) throw new IOException("replace");
            File.Replace(temp, target, target + ".bak");
        });
        files.When(f => f.Delete(temp)).Do(_ => throw new IOException("cleanup"));
        var sut = new AtomicFileWriter(files, NullLogger<AtomicFileWriter>.Instance);
        Action write = () => sut.Write(target, "new");
        write.Should().Throw<IOException>();
        File.ReadAllText(target).Should().Be("original");
        write.Should().NotThrow();
        File.ReadAllText(target).Should().Be("new");
        File.ReadAllText(target + ".bak").Should().Be("original");
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WriteOrReplaceFailurePreservesOriginal(bool tempFailure)
    {
        using var root = new TemporaryDirectory();
        var target = Path.Combine(root.Path, "data.json");
        File.WriteAllText(target, "original");
        var files = Substitute.For<IAtomicFileOperations>();
        if (tempFailure) files.WriteTemp(target, "new").Returns(_ => throw new IOException("write failed"));
        else
        {
            files.WriteTemp(target, "new").Returns(target + ".temp");
            files.When(f => f.Replace(target + ".temp", target, target + ".bak")).Do(_ => throw new IOException("replace failed"));
        }
        var sut = new AtomicFileWriter(files, NullLogger<AtomicFileWriter>.Instance);
        Action write = () => sut.Write(target, "new");
        write.Should().Throw<IOException>();
        File.ReadAllText(target).Should().Be("original");
    }

    [Fact]
    public async Task PreCancelledWritePreservesOriginal()
    {
        using var root = new TemporaryDirectory();
        var target = Path.Combine(root.Path, "data.json");
        File.WriteAllText(target, "original");
        var files = Substitute.For<IAtomicFileOperations>();
        var sut = new AtomicFileWriter(files, NullLogger<AtomicFileWriter>.Instance);
        Func<Task> write = () => sut.WriteAsync(target, "new", new CancellationToken(true));
        await write.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllText(target).Should().Be("original");
    }
}
