using api_backend.Services.Cms;

namespace api_backend.Models.Dto;

/// <summary>
/// The parts of the instance config (<c>cms.config.json</c>) the frontend needs; <see cref="SiteConfig"/> is the
/// effective site config shape (core + instance fields and groups) the admin form renders. <see cref="MachineTranslation"/>:
/// a DeepL key is set (the editor offers "Translate missing fields"; the key itself is never exposed).
/// <see cref="PageFields"/>: the instance's page fields the page settings show. <see cref="EditorCanvasWidth"/>:
/// <c>editor.canvasWidth</c> (null = the core column).
/// <see cref="Newsletter"/>: the admin shows its tab.
/// </summary>
public record InstanceConfig(bool PublicAuth, List<string> ExcludedBlocks, SiteConfigSchema SiteConfig,
	bool MachineTranslation, List<PageFieldDef> PageFields, int? EditorCanvasWidth = null, bool Newsletter = false);
