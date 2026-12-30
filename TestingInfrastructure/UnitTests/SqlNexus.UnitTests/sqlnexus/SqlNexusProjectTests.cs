using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SqlNexus.UnitTests.sqlnexus
{
    [TestClass]
    public class SqlNexusProjectTests
    {
        [TestMethod]
        public void ProjectContent_ExcludesObsoleteChmFiles()
        {
            string repositoryRoot = FindRepositoryRoot();
            XDocument project = XDocument.Load(Path.Combine(repositoryRoot, "sqlnexus", "sqlnexus.csproj"));
            XNamespace msbuild = "http://schemas.microsoft.com/developer/msbuild/2003";

            string[] chmFiles = project.Descendants(msbuild + "Content")
                .Select(item => (string)item.Attribute("Include"))
                .Where(path => path != null && path.EndsWith(".chm", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.AreEqual(0, chmFiles.Length, "Obsolete CHM help must not be copied to the build output.");
        }

        [DataTestMethod]
        [DataRow(@"sqlnexus\sqlnexus.chm")]
        [DataRow(@"sqlnexus\Help\sqlnexus.chm")]
        [DataRow(@"sqlnexus\Help\sqlnexus2.chm")]
        public void ObsoleteChmFile_IsRemoved(string relativePath)
        {
            string repositoryRoot = FindRepositoryRoot();
            string helpFile = Path.Combine(repositoryRoot, relativePath);

            bool exists = File.Exists(helpFile);

            Assert.IsFalse(exists, "Obsolete CHM help file must be removed: " + relativePath);
        }

        [DataTestMethod]
        [DataRow("Microsoft.IdentityModel.Abstractions")]
        [DataRow("Microsoft.IdentityModel.Tokens")]
        [DataRow("Microsoft.IdentityModel.Logging")]
        [DataRow("Microsoft.IdentityModel.JsonWebTokens")]
        [DataRow("System.IdentityModel.Tokens.Jwt")]
        [DataRow("Microsoft.Bcl.AsyncInterfaces")]
        [DataRow("Microsoft.Bcl.Cryptography")]
        [DataRow("Microsoft.Extensions.Logging.Abstractions")]
        [DataRow("System.Buffers")]
        [DataRow("System.Diagnostics.DiagnosticSource")]
        [DataRow("System.Memory")]
        [DataRow("System.Numerics.Vectors")]
        [DataRow("System.Runtime.CompilerServices.Unsafe")]
        [DataRow("System.Threading.Tasks.Extensions")]
        public void UpgradedBindingRedirect_MatchesProjectReference(string assemblyName)
        {
            string repositoryRoot = FindRepositoryRoot();
            XDocument project = XDocument.Load(Path.Combine(repositoryRoot, "sqlnexus", "sqlnexus.csproj"));
            XDocument config = XDocument.Load(Path.Combine(repositoryRoot, "sqlnexus", "app.config"));
            XNamespace msbuild = "http://schemas.microsoft.com/developer/msbuild/2003";
            XNamespace assemblyBinding = "urn:schemas-microsoft-com:asm.v1";

            XElement[] references = project.Descendants(msbuild + "Reference")
                .Where(item => ((string)item.Attribute("Include") ?? "").Split(',')[0] == assemblyName)
                .ToArray();
            XElement[] assemblies = config.Descendants(assemblyBinding + "dependentAssembly")
                .Where(item => (string)item.Element(assemblyBinding + "assemblyIdentity")?.Attribute("name") == assemblyName)
                .ToArray();

            Assert.AreEqual(1, references.Length, "Expected exactly one project reference for " + assemblyName);
            Assert.AreEqual(1, assemblies.Length, "Expected exactly one binding redirect for " + assemblyName);
            var reference = new AssemblyName((string)references[0].Attribute("Include"));
            XElement redirect = assemblies[0].Element(assemblyBinding + "bindingRedirect");
            Assert.IsNotNull(reference.Version, "Project reference must specify an assembly version for " + assemblyName);
            Assert.IsNotNull(redirect, "Missing binding redirect for " + assemblyName);
            Assert.AreEqual(reference.Version.ToString(), (string)redirect.Attribute("newVersion"), assemblyName);
            Assert.AreEqual("0.0.0.0-" + reference.Version, (string)redirect.Attribute("oldVersion"), assemblyName);
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "sqlnexus.sln")))
            {
                directory = directory.Parent;
            }

            if (directory == null)
            {
                throw new DirectoryNotFoundException("Could not locate the SqlNexus repository root.");
            }

            return directory.FullName;
        }
    }
}
