using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using api_backend.Models.Site;
using api_backend.Services.Pages;

namespace api_backend.Services.Cms;

/// <summary>Reads and validates <c>cms.config.json</c>; an invalid file stops the API on startup.</summary>
public static partial class CmsConfigLoader
{
	/// <summary>Config key for the file path, relative to the content root (<c>/app</c> in the image).</summary>
	public const string PathKey = "Cms:ConfigPath";
	public const string DefaultFileName = "cms.config.json";

	// strict: a typo in a key should fail loudly, not silently fall back to a default
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
	{
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
	};

	[GeneratedRegex("^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$")]
	private static partial Regex LangPattern();

	[GeneratedRegex(@"^\S{1,3}\z")]
	private static partial Regex SeparatorPattern();

	// hex or a plain CSS colour function (rgb, oklch...): ends up in a <style> tag, so no ; } < etc.
	// keep in sync with frontend/server/theme.js
	[GeneratedRegex(@"^(?:#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|[a-z]+\([0-9a-zA-Z.,%/ +-]*\))$")]
	private static partial Regex ColorPattern();

	// site config keys are read in code: config.fields.firmName
	[GeneratedRegex("^[a-z][a-zA-Z0-9]*$")]
	private static partial Regex IdentifierPattern();

	public static CmsConfig Load(IConfiguration config, IHostEnvironment env, ILogger logger)
	{
		var path = Path.Combine(env.ContentRootPath, config[PathKey] ?? DefaultFileName);
		if (!File.Exists(path))
		{
			logger.LogInformation("No instance config at {Path}, using defaults.", path);
			return CmsConfig.Default;
		}
		var cms = Parse(File.ReadAllText(path), path);
		logger.LogInformation("Instance config loaded from {Path}.", path);
		return cms;
	}

	public static CmsConfig Parse(string json, string source = DefaultFileName)
	{
		CmsConfig? cms;
		try
		{
			cms = JsonSerializer.Deserialize<CmsConfig>(json, Json);
		}
		catch (JsonException e)
		{
			throw new InvalidOperationException($"{source}: {e.Message}", e);
		}
		if (cms is null)
			throw new InvalidOperationException($"{source}: expected a JSON object.");

		var errors = Validate(cms);
		if (errors.Count > 0)
			throw new InvalidOperationException($"{source} is invalid:\n- {string.Join("\n- ", errors)}");
		return cms;
	}

	public static List<string> Validate(CmsConfig cms)
	{
		var errors = new List<string>();
		var slugs = new HashSet<string>();
		for (var i = 0; i < cms.Pages.Count; i++)
		{
			var page = cms.Pages[i];
			var at = $"pages[{i}] ({page.Slug})";
			if (PageSlugs.Validate(page.Slug) is { } slugError)
				errors.Add($"{at}: {slugError}");
			if (!slugs.Add(page.Slug))
				errors.Add($"{at}: duplicate slug.");
			if (string.IsNullOrWhiteSpace(page.Title) || page.Title.Length > 200)
				errors.Add($"{at}: title must be 1-200 characters.");
			if (page.Template is not null && !PageSlugs.IsKebabCase(page.Template))
				errors.Add($"{at}: template must be kebab-case (the file name in src/templates/).");
			if (!page.Editable && page.Template is null)
				errors.Add($"{at}: \"editable\": false needs a template (nothing else would render the page).");
			if (PageBlocks.Validate(page.Blocks) is { } blockError)
				errors.Add($"{at}: {blockError}");
		}
		ValidateLang(cms, errors);
		if (cms.Site.TitleSeparator is null || !SeparatorPattern().IsMatch(cms.Site.TitleSeparator))
			errors.Add("site.titleSeparator: must be 1-3 characters without spaces (e.g. |, -, ·).");
		foreach (var name in cms.Blocks.Exclude.Where(n => !PageSlugs.IsKebabCase(n)))
			errors.Add($"blocks.exclude: '{name}' is not a block name.");
		foreach (var (key, value) in cms.Theme.Colors)
		{
			if (!PageSlugs.IsKebabCase(key))
				errors.Add($"theme.colors: key '{key}' must be kebab-case (it becomes --color-{key}).");
			if (!ColorPattern().IsMatch(value))
				errors.Add($"theme.colors.{key}: '{value}' is not a colour (hex like #0f766e or a function like oklch(...)).");
		}
		ValidateSiteConfig(cms.SiteConfig, errors);
		ValidatePageFields(cms, errors);
		if (cms.Newsletter is { Enabled: true, Series: false, PostEmails: false })
			errors.Add("newsletter: with both series and postEmails off nothing would ever be sent.");
		if (cms.Editor.CanvasWidth is { } width
			&& width is < CmsEditorConfig.MinCanvasWidth or > CmsEditorConfig.MaxCanvasWidth)
			errors.Add($"editor.canvasWidth: must be {CmsEditorConfig.MinCanvasWidth}-{CmsEditorConfig.MaxCanvasWidth} (px).");
		return errors;
	}

	private static void ValidateLang(CmsConfig cms, List<string> errors)
	{
		var lang = cms.Site.Lang;
		if (lang is null || lang.Default is null || lang.Localization is null)
		{
			errors.Add("site.lang: must be a language tag or { \"default\", \"localization\" }.");
			return;
		}
		var bad = lang.Tags.Where(t => t is null || !LangPattern().IsMatch(t)).ToList();
		foreach (var tag in bad)
			errors.Add($"site.lang: '{tag}' is not a language tag (e.g. en, de, en-GB).");
		if (bad.Count > 0 || !lang.IsLocalized)
			return;

		// the code (primary subtag) is the URL prefix: /de/about
		var codes = new HashSet<string>();
		foreach (var tag in lang.Tags)
		{
			var code = CmsSiteLang.CodeOf(tag);
			if (!codes.Add(code))
				errors.Add($"site.lang: '{tag}' has the same language code '{code}' as another language (one per code: it is the URL prefix).");
			else if (PageSlugs.Reserved.Contains(code) || cms.Pages.Any(p => p.Slug == code))
				errors.Add($"site.lang: language code '{code}' is a reserved or configured page slug (it would be the URL prefix).");
		}
	}

	private static void Key(List<string> errors, string at, string key, HashSet<string> seen)
	{
		if (key is null || !IdentifierPattern().IsMatch(key) || key.Length > ConfigLimits.MaxKeyLength)
			errors.Add($"{at}: key '{key}' must be a camelCase identifier (letters and digits, starting lowercase).");
		else if (!seen.Add(key))
			errors.Add($"{at}: duplicate key '{key}'.");
	}

	private static void Label(List<string> errors, string at, string label)
	{
		if (string.IsNullOrWhiteSpace(label) || label.Length > 100)
			errors.Add($"{at}: label must be 1-100 characters.");
	}

	private static void ValidatePageFields(CmsConfig cms, List<string> errors)
	{
		var keys = new HashSet<string>();
		for (var i = 0; i < cms.PageFields.Count; i++)
		{
			var field = cms.PageFields[i];
			var at = $"pageFields[{i}]";
			Key(errors, at, field.Key, keys);
			Label(errors, at, field.Label);
			if (field.Type == PageFieldType.Select)
			{
				if (field.Options.Count == 0)
					errors.Add($"{at}: a select needs options.");
				var values = new HashSet<string>();
				foreach (var option in field.Options)
				{
					if (string.IsNullOrWhiteSpace(option.Value) || option.Value.Length > ConfigLimits.MaxKeyLength
						|| option.Value != option.Value.Trim())
						errors.Add($"{at}: option values must be 1-{ConfigLimits.MaxKeyLength} characters without outer spaces.");
					else if (!values.Add(option.Value))
						errors.Add($"{at}: duplicate option '{option.Value}'.");
					Label(errors, $"{at} option '{option.Value}'", option.Label);
				}
			}
			else if (field.Options.Count > 0)
				errors.Add($"{at}: options are for type select only.");
			if (field.Group is not null && (string.IsNullOrWhiteSpace(field.Group) || field.Group.Length > 100))
				errors.Add($"{at}: group must be 1-100 characters.");
			if (field.PostDefault is not null && field.Default is null)
				errors.Add($"{at}: postDefault needs a default.");
			foreach (var value in new[] { field.Default, field.PostDefault }.OfType<string>())
			{
				if (field.Type is not (PageFieldType.Select or PageFieldType.Checkbox))
					errors.Add($"{at}: a default is for types select and checkbox only.");
				else if (field.Type == PageFieldType.Checkbox
					? value is not ("true" or "false")
					: field.Options.All(o => o.Value != value))
					errors.Add($"{at}: default '{value}' must be {(field.Type == PageFieldType.Checkbox ? "true or false" : "one of the options")}.");
			}
		}
		for (var i = 0; i < cms.Pages.Count; i++)
			if (PageFieldValues.Normalize(cms.PageFields, cms.Pages[i].Fields).Error is { } fieldError)
				errors.Add($"pages[{i}] ({cms.Pages[i].Slug}).fields: {fieldError}");
	}

	private static void ValidateSiteConfig(SiteConfigSchema schema, List<string> errors)
	{
		void Key(string at, string key, HashSet<string> seen) => CmsConfigLoader.Key(errors, at, key, seen);
		void Label(string at, string label) => CmsConfigLoader.Label(errors, at, label);

		var fieldKeys = new HashSet<string>();
		for (var i = 0; i < schema.Fields.Count; i++)
		{
			var field = schema.Fields[i];
			var at = $"siteConfig.fields[{i}]";
			Key(at, field.Key, fieldKeys);
			Label(at, field.Label);
			if (field.Type == ConfigFieldType.Address)
				errors.Add($"{at}: type address is for group entries only.");
		}

		var groupKeys = new HashSet<string>();
		for (var i = 0; i < schema.Groups.Count; i++)
		{
			var group = schema.Groups[i];
			var at = $"siteConfig.groups[{i}]";
			Key(at, group.Key, groupKeys);
			Label(at, group.Label);
			var presetKeys = new HashSet<string>();
			for (var j = 0; j < group.Presets.Count; j++)
			{
				Key($"{at}.presets[{j}]", group.Presets[j].Key, presetKeys);
				Label($"{at}.presets[{j}]", group.Presets[j].Label);
			}
			foreach (var key in group.Defaults.Concat(group.Required).Where(k => !presetKeys.Contains(k)).Distinct())
				errors.Add($"{at}: '{key}' in defaults/required is not one of its presets.");
			if (group.Presets.Count == 0 && !group.AllowCustom)
				errors.Add($"{at}: no presets and allowCustom false: nothing could be added.");
		}
	}
}
