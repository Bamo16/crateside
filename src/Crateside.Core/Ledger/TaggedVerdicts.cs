using AbleKit.Tags;
using Crateside.Core.Ableton;
using Crateside.Core.Audit;
using Microsoft.Extensions.Logging;

namespace Crateside.Core.Ledger;

/// <summary>Records which verdicts' keys the stems in Staging and the library carry (ADR 0119).</summary>
public sealed class TaggedVerdicts(
    LedgerStore ledger,
    CratesidePaths paths,
    FileIndexReader index,
    FolderInfoReader folderInfo,
    ILogger<TaggedVerdicts> logger
)
{
    public void Mark()
    {
        try
        {
            var report = TagAudit.Run(
                ledger.Read(),
                [AuditRoot.Written(paths.StagingFolder), AuditRoot.Mirrored(paths.LibraryFolder)],
                TagAudit.Using(index, folderInfo)
            );

            if (ledger.MarkTagged(report.Stems) is > 0 and var marked)
                logger.LogInformation("Recorded {Count} verdicts as tagged", marked);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Which verdicts the stems are tagged with could not be read");
        }
    }
}
