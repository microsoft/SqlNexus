using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SqlNexus.UnitTests.sqlnexus
{
    [TestClass]
    public class SqlNexusPostProcessingScriptTests
    {
        [DataTestMethod]
        [DataRow("tbl_fltmc_filters")]
        [DataRow("tbl_fltmc_instances")]
        public void FilterDriverEnrichment_DynamicCommands_UseCaseSensitiveSystemProcedureName(string tableName)
        {
            MatchCollection commands = ReadEnrichmentCommands(tableName);

            foreach (Match command in commands)
            {
                Assert.AreEqual("sys.sp_executesql", command.Groups["procedure"].Value,
                    "Both exact-altitude and fallback updates must resolve on case-sensitive databases.");
            }
        }

        [DataTestMethod]
        [DataRow("tbl_fltmc_filters")]
        [DataRow("tbl_fltmc_instances")]
        public void FilterDriverEnrichment_FallbackJoin_UsesDeclaredAliasCase(string tableName)
        {
            MatchCollection commands = ReadEnrichmentCommands(tableName);
            string fallbackQuery = commands[1].Groups["query"].Value;

            StringAssert.Contains(fallbackQuery, "FROM dbo." + tableName + " f1");
            Match altitude = Regex.Match(fallbackQuery,
                @"FLOOR\(CAST\((?<alias>\w+)\.Altitude AS float\)\)");

            Assert.IsTrue(altitude.Success, "The integer-altitude fallback join was not found.");
            Assert.AreEqual("f1", altitude.Groups["alias"].Value,
                "The fallback altitude reference must match the declared alias on case-sensitive databases.");
            StringAssert.Contains(fallbackQuery, "AND f1.Company IS NULL");
        }

        private static MatchCollection ReadEnrichmentCommands(string tableName)
        {
            string script = File.ReadAllText(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "SQLNexus_PostProcessing.sql"));
            MatchCollection commands = Regex.Matches(script,
                @"N'UPDATE dbo\." + Regex.Escape(tableName) +
                @"\b(?<query>[^']+)';\s*EXEC\s+(?<procedure>[\w.]+)\s+@query2?;");

            Assert.AreEqual(2, commands.Count,
                "Both exact-altitude and integer-altitude fallback commands must be present.");
            return commands;
        }
    }
}
