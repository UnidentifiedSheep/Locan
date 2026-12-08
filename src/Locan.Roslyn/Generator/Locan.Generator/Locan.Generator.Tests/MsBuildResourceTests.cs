using Locan.Generator.Tests.Utils;
using Xunit;

namespace Locan.Generator.Tests;

/// <summary>
/// End-to-end checks of buildTransitive/Locan.Generator.props and .targets with real dotnet builds.
/// </summary>
[Trait("Category", "MSBuild")]
public sealed class MsBuildResourceTests
{
	[Fact]
	public void ResourcesFromTransitiveReferencesAreCopiedPerProjectOnBuildAndPublish()
	{
		using var workspace = new MsBuildTestWorkspace();

		// Host -> App -> ModA, Host -> ModB. Every project uses the same file names.
		workspace.AddProject("ModA");
		workspace.AddProject("ModB");
		workspace.AddProject("App", references: "ModA");
		workspace.AddProject("Host", references: ["App", "ModB"]);

		foreach (var project in new[] { "ModA", "ModB", "App", "Host" })
		{
			workspace.WriteFile($"{project}/Localization/en.json");
			workspace.WriteFile($"{project}/Localization/errors/ru.json");
		}

		string[] expected =
		[
			"Locan/App/en.json",
			"Locan/App/errors/ru.json",
			"Locan/Host/en.json",
			"Locan/Host/errors/ru.json",
			"Locan/ModA/en.json",
			"Locan/ModA/errors/ru.json",
			"Locan/ModB/en.json",
			"Locan/ModB/errors/ru.json",
		];

		Assert.Equal(expected, workspace.Build("Host"));
		Assert.Equal(expected, workspace.Publish("Host"));
	}

	[Fact]
	public void DefaultResourcesAreUsedForGenerationAndCopy()
	{
		using var workspace = new MsBuildTestWorkspace();
		workspace.AddProject("Mod");
		workspace.WriteFile("Mod/Localization/en.json");
		workspace.WriteFile("Mod/Other/ignored.json");

		var additionalFiles = workspace.GetItems("Mod", "AdditionalFiles");

		Assert.Contains("Localization/en.json", additionalFiles);
		Assert.DoesNotContain("ignored.json", additionalFiles);
		Assert.Equal(["Locan/Mod/en.json"], workspace.Build("Mod"));
	}

	[Fact]
	public void ExplicitResourcesDisableDefaultResources()
	{
		using var workspace = new MsBuildTestWorkspace();
		workspace.AddProject("Mod", items: """<LocanResource Include="Other/*.json" />""");
		workspace.WriteFile("Mod/Localization/en.json");
		workspace.WriteFile("Mod/Other/explicit.json");

		Assert.Equal(["Locan/Mod/explicit.json"], workspace.Build("Mod"));
	}

	[Fact]
	public void DefaultResourcesCanBeDisabled()
	{
		using var workspace = new MsBuildTestWorkspace();
		workspace.AddProject("Mod", properties: "<EnableDefaultLocanResourceItems>false</EnableDefaultLocanResourceItems>");
		workspace.WriteFile("Mod/Localization/en.json");

		Assert.Empty(workspace.Build("Mod"));
	}

	[Fact]
	public void DefaultDirectoryAndOutputSubdirectoryCanBeConfigured()
	{
		using var workspace = new MsBuildTestWorkspace();
		workspace.AddProject("Mod", properties: """
			<LocanDefaultResourceDirectory>Resources/Texts</LocanDefaultResourceDirectory>
			<LocanOutputSubdirectory>Shared</LocanOutputSubdirectory>
			""");
		workspace.WriteFile("Mod/Localization/ignored.json");
		workspace.WriteFile("Mod/Resources/Texts/nested/en.json");

		Assert.Equal(["Locan/Shared/nested/en.json"], workspace.Build("Mod"));
	}

	[Fact]
	public void ResourcesWithCopyToOutputFalseAreNotCopiedToReferencingProjects()
	{
		using var workspace = new MsBuildTestWorkspace();
		workspace.AddProject("Mod", items: """
			<LocanResource Include="Localization/**/*.json" CopyToOutput="false" />
			""");
		workspace.AddProject("Host", references: "Mod");
		workspace.WriteFile("Mod/Localization/en.json");

		Assert.Contains("Localization/en.json", workspace.GetItems("Mod", "AdditionalFiles"));
		Assert.Empty(workspace.Build("Host"));
	}
}
