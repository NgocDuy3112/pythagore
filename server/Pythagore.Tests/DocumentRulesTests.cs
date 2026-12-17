using Pythagore.Module.Documents;

namespace Pythagore.Tests;

public class DocumentRulesTests
{
    [Fact]
    public void Public_document_is_viewable_by_everyone()
    {
        Assert.True(DocumentRules.CanView(DocumentVisibility.Public, "owner-1", "someone-else"));
        Assert.True(DocumentRules.CanView(DocumentVisibility.Public, "owner-1", "owner-1"));
    }

    [Fact]
    public void Owner_document_is_viewable_only_by_owner()
    {
        Assert.True(DocumentRules.CanView(DocumentVisibility.Owner, "owner-1", "owner-1"));
        Assert.False(DocumentRules.CanView(DocumentVisibility.Owner, "owner-1", "someone-else"));
    }

    [Fact]
    public void Only_owner_can_modify()
    {
        Assert.True(DocumentRules.CanModify("owner-1", "owner-1"));
        Assert.False(DocumentRules.CanModify("owner-1", "someone-else"));
    }

    [Theory]
    [InlineData("bai-giang.pdf", 1000, null)]
    [InlineData("anh.png", 1000, null)]
    [InlineData("phan-mem.exe", 1000, "Loại file không được phép")]
    [InlineData("script.sh", 1000, "Loại file không được phép")]
    [InlineData("khong-co-ten", 1000, "Loại file không được phép")]
    public void ValidateFile_checks_extension(string fileName, long size, string? expectedError)
    {
        Assert.Equal(expectedError, DocumentRules.ValidateFile(fileName, size, 10_000_000));
    }

    [Fact]
    public void ValidateFile_checks_size_and_empty()
    {
        Assert.NotNull(DocumentRules.ValidateFile("a.pdf", 0, 1000));
        Assert.NotNull(DocumentRules.ValidateFile("a.pdf", 1001, 1000));
        Assert.Null(DocumentRules.ValidateFile("a.pdf", 1000, 1000));
    }

    [Theory]
    [InlineData("hop-dong.PDF", "application/pdf")]
    [InlineData("anh.JPG", "image/jpeg")]
    [InlineData("file未知.bin", "application/octet-stream")]
    public void MimeType_is_derived_from_extension(string fileName, string expected)
    {
        Assert.Equal(expected, DocumentRules.MimeTypeFor(fileName));
    }
}
