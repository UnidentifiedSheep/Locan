using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Locan.Generator.Tests.Utils;

/// <summary>
/// Temporary directory with SDK projects that import the real buildTransitive props/targets
/// of Locan.Generator, built with the dotnet CLI.
/// </summary>
internal sealed class MsBuildTestWorkspace : IDisposable
{
	private static readonly string BuildTransitiveDirectory = FindBuildTransitiveDirectory();

	public MsBuildTestWorkspace()
	{
		Root = Path.Combine(Path.GetTempPath(), "locan-msbuild-tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Root);
	}

	public string Root { get; }

	public void AddProject(
		string name,
		string properties = "",
		string items = "",
		params string[] references)
	{
		var projectReferences = string.Concat(
			references.Select(reference => $"""<ProjectReference Include="../{reference}/{reference}.csproj" />"""));

		WriteFile($"{name}/{name}.csproj", $"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <Import Project="{Path.Combine(BuildTransitiveDirectory, "Locan.Generator.props")}" />
			  <PropertyGroup>
			    <TargetFramework>net10.0</TargetFramework>
			    {properties}
			  </PropertyGroup>
			  <ItemGroup>
			    {projectReferences}
			    {items}
			  </ItemGroup>
			  <Import Project="{Path.Combine(BuildTransitiveDirectory, "Locan.Generator.targets")}" />
			</Project>
			""");
		WriteFile($"{name}/Class1.cs", $"namespace {name}; public static class Marker {{ }}");
	}

	public void WriteFile(string relativePath, string content = "{}")
	{
		var path = Path.Combine(Root, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
	}

	public string[] Build(string project)
	{
		RunDotnet($"build {project} -c Debug");
		return ListLocanFiles(Path.Combine(Root, project, "bin", "Debug", "net10.0"));
	}

	public string[] Publish(string project)
	{
		var output = Path.Combine(Root, "publish", project);
		RunDotnet($"publish {project} -c Debug -o \"{output}\"");
		return ListLocanFiles(output);
	}

	public string GetItems(string project, string itemType) =>
		RunDotnet($"msbuild {project} -getItem:{itemType}");

	public void Dispose()
	{
		try
		{
			Directory.Delete(Root, recursive: true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private static string[] ListLocanFiles(string outputDirectory)
	{
		var locanDirectory = Path.Combine(outputDirectory, "Locan");
		if (!Directory.Exists(locanDirectory))
			return [];

		return Directory
			.EnumerateFiles(locanDirectory, "*", SearchOption.AllDirectories)
			.Select(file => Path.GetRelativePath(outputDirectory, file).Replace('\\', '/'))
			.Order(StringComparer.Ordinal)
			.ToArray();
	}

	private string RunDotnet(string arguments)
	{
		var startInfo = new ProcessStartInfo("dotnet", $"{arguments} -nologo -nodeReuse:false -p:UseSharedCompilation=false")
		{
			WorkingDirectory = Root,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};

		// The test host runs inside an MSBuild-launched process; do not leak its MSBuild settings.
		foreach (var key in Environment.GetEnvironmentVariables().Keys.Cast<string>())
		{
			if (key.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase) ||
				key.StartsWith("MSBUILD", StringComparison.Ordinal))
				startInfo.Environment.Remove(key);
		}

		startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
		startInfo.Environment["DOTNET_NOLOGO"] = "1";

		using var process = Process.Start(startInfo)!;
		var output = new StringBuilder();
		process.OutputDataReceived += (_, e) => output.AppendLine(e.Data);
		process.ErrorDataReceived += (_, e) => output.AppendLine(e.Data);
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();

		if (!process.WaitForExit(TimeSpan.FromMinutes(3)))
		{
			process.Kill(entireProcessTree: true);
			Assert.Fail($"dotnet {arguments} timed out.\n{output}");
		}

		process.WaitForExit();
		Assert.True(process.ExitCode == 0, $"dotnet {arguments} failed with exit code {process.ExitCode}.\n{output}");
		return output.ToString();
	}

	private static string FindBuildTransitiveDirectory()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			var candidate = Path.Combine(directory.FullName, "Locan.Generator", "buildTransitive");
			if (File.Exists(Path.Combine(candidate, "Locan.Generator.targets")))
				return candidate;
		}

		throw new DirectoryNotFoundException("Locan.Generator/buildTransitive was not found above the test output directory.");
	}
}
