using CMS.DataEngine;
using CMS.FormEngine;
using CMS.Modules;

namespace Supertext.Kentico.Xperience.Translation.Reviews;

/// <summary>
/// Creates (and later extends) the module <c>Supertext.Kentico.Xperience.Translation</c> and its class
/// <see cref="SupertextReviewInfo.CLASS_NAME"/> with the table <c>Supertext_Review</c> at application start, the way
/// Xperience packages add their own tables. New fields are added to an existing table; nothing is ever removed.
/// </summary>
public sealed class ReviewsInstaller(IInfoProvider<ResourceInfo> resourceProvider)
{
    /// <summary>The module's code name.</summary>
    public const string ResourceName = "Supertext.Kentico.Xperience.Translation";

    /// <summary>Creates or updates the module and the table.</summary>
    public void Install()
    {
        var resource = resourceProvider.Get(ResourceName) ?? new ResourceInfo();
        resource.ResourceName = ResourceName;
        resource.ResourceDisplayName = "Supertext Translation";
        resource.ResourceDescription = "Supertext AI and reviewed translation (NuGet package Supertext.Kentico.Xperience.Translation).";
        resource.ResourceIsInDevelopment = false;
        if (resource.HasChanged)
        {
            resourceProvider.Set(resource);
        }

        var info = DataClassInfoProvider.GetDataClassInfo(SupertextReviewInfo.CLASS_NAME) ?? DataClassInfo.New(SupertextReviewInfo.CLASS_NAME);
        info.ClassName = SupertextReviewInfo.CLASS_NAME;
        info.ClassTableName = SupertextReviewInfo.CLASS_NAME.Replace('.', '_');
        info.ClassDisplayName = "Supertext reviewed translation";
        info.ClassType = ClassType.OTHER;
        info.ClassResourceID = resource.ResourceID;

        var form = FormHelper.GetBasicFormDefinition(nameof(SupertextReviewInfo.SupertextReviewID));
        Add(form, nameof(SupertextReviewInfo.SupertextReviewGuid), FieldDataType.Guid, allowEmpty: false);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewOrderGuid), FieldDataType.Guid);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewOrderItems), FieldDataType.Integer);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewTranslationID), FieldDataType.Text, size: 100);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewContentItemID), FieldDataType.Integer, allowEmpty: false);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewWebPageItemID), FieldDataType.Integer);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewWebsiteChannelID), FieldDataType.Integer);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewItemName), FieldDataType.Text, size: 200);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewSourceLanguage), FieldDataType.Text, size: 200);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewTargetLanguage), FieldDataType.Text, size: 200);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewStatus), FieldDataType.Text, size: 20);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewService), FieldDataType.Text, size: 100);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewPrice), FieldDataType.Double);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewCurrency), FieldDataType.Text, size: 10);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewWords), FieldDataType.Integer);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewUserID), FieldDataType.Integer);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewOrdered), FieldDataType.DateTime);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewDue), FieldDataType.DateTime);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewWritten), FieldDataType.DateTime);
        Add(form, nameof(SupertextReviewInfo.SupertextReviewError), FieldDataType.LongText);

        if (info.ClassID > 0)
        {
            var existing = new FormInfo(info.ClassFormDefinition);
            existing.CombineWithForm(form, new CombineWithFormSettings());
            info.ClassFormDefinition = existing.GetXmlDefinition();
        }
        else
        {
            info.ClassFormDefinition = form.GetXmlDefinition();
        }
        if (info.HasChanged)
        {
            DataClassInfoProvider.SetDataClassInfo(info);
        }
    }

    private static void Add(FormInfo form, string name, string dataType, int size = 0, bool allowEmpty = true)
        => form.AddFormItem(new FormFieldInfo
        {
            Name = name,
            DataType = dataType,
            Size = size,
            AllowEmpty = allowEmpty,
            Visible = true,
            Enabled = true,
        });
}
