using System.Data;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;
using Supertext.Kentico.Xperience.Translation.Reviews;

[assembly: RegisterObjectType(typeof(SupertextReviewInfo), SupertextReviewInfo.OBJECT_TYPE)]

namespace Supertext.Kentico.Xperience.Translation.Reviews;

/// <summary>
/// One item of a reviewed translation (Supertext's fused file order) in one target language. The items ordered
/// together share <see cref="SupertextReviewOrderGuid"/>, and per language one Supertext order
/// (<see cref="SupertextReviewTranslationID"/>). The table is created by <see cref="ReviewsInstaller"/>.
/// </summary>
public partial class SupertextReviewInfo : AbstractInfo<SupertextReviewInfo, IInfoProvider<SupertextReviewInfo>>, IInfoWithId
{
    /// <summary>Object type.</summary>
    public const string OBJECT_TYPE = "supertexttranslation.review";

    /// <summary>The class (and table <c>Supertext_Review</c>).</summary>
    public const string CLASS_NAME = "Supertext.Review";

    /// <summary>Type information.</summary>
    public static readonly ObjectTypeInfo TYPEINFO = new(typeof(IInfoProvider<SupertextReviewInfo>), OBJECT_TYPE, CLASS_NAME, nameof(SupertextReviewID), null, nameof(SupertextReviewGuid), null, null, null, null, null)
    {
        TouchCacheDependencies = true,
        ContinuousIntegrationSettings = { Enabled = false },
    };

    /// <summary>Status: sent to Supertext, being reviewed.</summary>
    public const string StatusInProgress = "in_progress";

    /// <summary>Status: delivered and written into a draft.</summary>
    public const string StatusWritten = "written";

    /// <summary>Status: Supertext reported a failure, or the delivery couldn't be written (see the error).</summary>
    public const string StatusFailed = "failed";

    [DatabaseField] public virtual int SupertextReviewID { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewID)), 0); set => SetValue(nameof(SupertextReviewID), value); }
    [DatabaseField] public virtual Guid SupertextReviewGuid { get => ValidationHelper.GetGuid(GetValue(nameof(SupertextReviewGuid)), Guid.Empty); set => SetValue(nameof(SupertextReviewGuid), value); }

    /// <summary>The package's order (shared by all items and languages ordered together); written into the file's reference.</summary>
    [DatabaseField] public virtual Guid SupertextReviewOrderGuid { get => ValidationHelper.GetGuid(GetValue(nameof(SupertextReviewOrderGuid)), Guid.Empty); set => SetValue(nameof(SupertextReviewOrderGuid), value); }

    /// <summary>How many items Supertext's order holds (1 for a single item).</summary>
    [DatabaseField] public virtual int SupertextReviewOrderItems { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewOrderItems)), 1); set => SetValue(nameof(SupertextReviewOrderItems), value); }

    /// <summary>Supertext's order id (UUID), shared by the items of one language.</summary>
    [DatabaseField] public virtual string SupertextReviewTranslationID { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewTranslationID)), string.Empty); set => SetValue(nameof(SupertextReviewTranslationID), value); }

    /// <summary>The content item.</summary>
    [DatabaseField] public virtual int SupertextReviewContentItemID { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewContentItemID)), 0); set => SetValue(nameof(SupertextReviewContentItemID), value); }

    /// <summary>For a web page: its <c>WebPageItemID</c> (0 in Content hub).</summary>
    [DatabaseField] public virtual int SupertextReviewWebPageItemID { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewWebPageItemID)), 0); set => SetValue(nameof(SupertextReviewWebPageItemID), value, 0); }

    /// <summary>For a web page: its website channel (0 in Content hub).</summary>
    [DatabaseField] public virtual int SupertextReviewWebsiteChannelID { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewWebsiteChannelID)), 0); set => SetValue(nameof(SupertextReviewWebsiteChannelID), value, 0); }

    /// <summary>The item's display name when ordered (for the history).</summary>
    [DatabaseField] public virtual string SupertextReviewItemName { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewItemName)), string.Empty); set => SetValue(nameof(SupertextReviewItemName), value); }

    /// <summary>Source language code name.</summary>
    [DatabaseField] public virtual string SupertextReviewSourceLanguage { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewSourceLanguage)), string.Empty); set => SetValue(nameof(SupertextReviewSourceLanguage), value); }

    /// <summary>Target language code name.</summary>
    [DatabaseField] public virtual string SupertextReviewTargetLanguage { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewTargetLanguage)), string.Empty); set => SetValue(nameof(SupertextReviewTargetLanguage), value); }

    /// <summary>One of <see cref="StatusInProgress"/>, <see cref="StatusWritten"/>, <see cref="StatusFailed"/>.</summary>
    [DatabaseField] public virtual string SupertextReviewStatus { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewStatus)), string.Empty); set => SetValue(nameof(SupertextReviewStatus), value); }

    /// <summary>Supertext's name of the service (Verification, Optimisation), for display.</summary>
    [DatabaseField] public virtual string SupertextReviewService { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewService)), string.Empty); set => SetValue(nameof(SupertextReviewService), value); }

    /// <summary>The price of Supertext's order (in <see cref="SupertextReviewCurrency"/>); on the order's first item only (0 on the others).</summary>
    [DatabaseField] public virtual double SupertextReviewPrice { get => ValidationHelper.GetDouble(GetValue(nameof(SupertextReviewPrice)), 0); set => SetValue(nameof(SupertextReviewPrice), value); }

    /// <summary>The workspace's currency (e.g. CHF).</summary>
    [DatabaseField] public virtual string SupertextReviewCurrency { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewCurrency)), string.Empty); set => SetValue(nameof(SupertextReviewCurrency), value); }

    /// <summary>Words counted by Supertext.</summary>
    [DatabaseField] public virtual int SupertextReviewWords { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewWords)), 0); set => SetValue(nameof(SupertextReviewWords), value); }

    /// <summary>Who ordered.</summary>
    [DatabaseField] public virtual int SupertextReviewUserID { get => ValidationHelper.GetInteger(GetValue(nameof(SupertextReviewUserID)), 0); set => SetValue(nameof(SupertextReviewUserID), value); }

    /// <summary>When it was ordered.</summary>
    [DatabaseField] public virtual DateTime SupertextReviewOrdered { get => ValidationHelper.GetDateTime(GetValue(nameof(SupertextReviewOrdered)), DateTimeHelper.ZERO_TIME); set => SetValue(nameof(SupertextReviewOrdered), value); }

    /// <summary>Expected delivery (order time + Supertext's estimate).</summary>
    [DatabaseField] public virtual DateTime SupertextReviewDue { get => ValidationHelper.GetDateTime(GetValue(nameof(SupertextReviewDue)), DateTimeHelper.ZERO_TIME); set => SetValue(nameof(SupertextReviewDue), value, DateTimeHelper.ZERO_TIME); }

    /// <summary>When the delivery was written into a draft.</summary>
    [DatabaseField] public virtual DateTime SupertextReviewWritten { get => ValidationHelper.GetDateTime(GetValue(nameof(SupertextReviewWritten)), DateTimeHelper.ZERO_TIME); set => SetValue(nameof(SupertextReviewWritten), value, DateTimeHelper.ZERO_TIME); }

    /// <summary>Why it failed, or what the import left out (plain text).</summary>
    [DatabaseField] public virtual string SupertextReviewError { get => ValidationHelper.GetString(GetValue(nameof(SupertextReviewError)), string.Empty); set => SetValue(nameof(SupertextReviewError), value, string.Empty); }

    /// <inheritdoc />
    protected override void DeleteObject() => Provider.Delete(this);

    /// <inheritdoc />
    protected override void SetObject() => Provider.Set(this);

    /// <summary>Creates an empty object.</summary>
    public SupertextReviewInfo() : base(TYPEINFO)
    {
    }

    /// <summary>Creates an object from a database row.</summary>
    public SupertextReviewInfo(DataRow dr) : base(TYPEINFO, dr)
    {
    }
}
