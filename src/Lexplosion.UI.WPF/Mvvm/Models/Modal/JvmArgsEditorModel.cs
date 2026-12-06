using Lexplosion.UI.WPF.Core.ViewModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lexplosion.UI.WPF.Mvvm.Models.Modal
{
    public sealed class JvmArgEntry : ObservableObject
    {
        private string _key;
        public string Key
        {
            get => _key;
            set
            {
                _key = value;
                OnPropertyChanged();
            }
        }

        private string _value;
        public string Value
        {
            get => _value;
            set
            {
                _value = value;
                OnPropertyChanged();
            }
        }

        public JvmArgEntry()
        {
        }

        internal string Separator { get; set; }

        public JvmArgEntry(string key, string value)
        {
            Key = key;
            Value = value;
        }
    }

    public sealed class JvmArgsEditorModel
    {

        private static readonly Regex XFlagRegex = new(@"^(-X(?:mx|ms|mn|ss))(\d+[kKmMgGtT]?)$", RegexOptions.Compiled);

        private static readonly HashSet<string> OptionsWithOperand = new(StringComparer.Ordinal)
        {
            "--add-opens",
            "--add-exports",
            "--add-reads",
            "--add-modules",
            "--limit-modules",
            "--module-path",
            "--upgrade-module-path",
            "--patch-module",
            "--class-path",
            "-cp",
            "-classpath",
            "-p",
        };

        public List<JvmArgEntry> Parse(string args)
        {
            if (string.IsNullOrWhiteSpace(args))
                return new List<JvmArgEntry>();

            var tokens = SplitArgs(args);
            var entries = new List<JvmArgEntry>();

            for (var i = 0; i < tokens.Count; i++)
            {
                var token = tokens[i];

                if (OptionsWithOperand.Contains(token) && i + 1 < tokens.Count && !tokens[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    entries.Add(new JvmArgEntry(token, tokens[++i]) { Separator = " " });
                    continue;
                }

                entries.Add(ParseToken(token));
            }

            return entries;
        }

        /// <summary>
        /// Splits the command line without discarding quotes or escaped quotes.
        /// </summary>
        private List<string> SplitArgs(string args)
        {
            var result = new List<string>();
            var start = 0;
            var quoted = false;
            var backslashes = 0;

            for (var i = 0; i < args.Length; i++)
            {
                var character = args[i];

                if (character == '"'
                    && backslashes % 2 == 0)
                {
                    quoted = !quoted;
                }

                if (!quoted && char.IsWhiteSpace(character))
                {
                    if (i > start)
                        result.Add(args.Substring(start, i - start));

                    start = i + 1;
                }

                backslashes = character == '\\' ? backslashes + 1 : 0;
            }

            if (start < args.Length)
                result.Add(args.Substring(start));

            return result;
        }

        private JvmArgEntry ParseToken(string token)
        {
            var equalsIndex = token.IndexOf('=');

            if (token.StartsWith("-", StringComparison.Ordinal) && equalsIndex > 0 && token.IndexOf('"', 0, equalsIndex) < 0)
                return new JvmArgEntry(token.Substring(0, equalsIndex), token.Substring(equalsIndex + 1)) { Separator = "=" };

            var match = XFlagRegex.Match(token);

            if (match.Success)
                return new JvmArgEntry(match.Groups[1].Value, match.Groups[2].Value) { Separator = string.Empty };

            return new JvmArgEntry(token, string.Empty);
        }

        /// <summary>
        /// Preserves explicit separators and quotes when serializing edited arguments.
        /// </summary>
        private static string BuildEntry(JvmArgEntry entry)
        {
            var key = entry.Key ?? string.Empty;
            var value = entry.Value ?? string.Empty;

            if (entry.Separator == "=" && value.Length == 0)
                return key + "=";

            if (value.Length == 0)
                return key;

            var separator = entry.Separator;

            if (separator == null)
            {
                if (OptionsWithOperand.Contains(key))
                    separator = " ";
                else
                    separator = XFlagRegex.IsMatch(key + value) ? string.Empty : "=";
            }


            return key + separator + value;
        }

        public string Rebuild(List<JvmArgEntry> entries)
        {
            return entries == null ? string.Empty : string.Join(" ", entries.Select(BuildEntry));
        }

        /// <summary>
        /// Checks command line quoting without restricting JVM-specific options.
        /// </summary>
        public bool HasBalancedQuotes(string args)
        {
            var quoted = false;
            var backslashes = 0;

            foreach (var character in args ?? string.Empty)
            {
                if (character == '"' && backslashes % 2 == 0)
                    quoted = !quoted;

                backslashes = character == '\\' ? backslashes + 1 : 0;
            }

            return !quoted;
        }

        /// <summary>
        /// Rejects plain text, unmatched quotes and missing operands before importing.
        /// Unknown JVM switches remain supported.
        /// </summary>
        public bool IsArgumentList(string args)
        {
            if (string.IsNullOrWhiteSpace(args) || !HasBalancedQuotes(args))
                return false;

            var tokens = SplitArgs(args);

            for (var i = 0; i < tokens.Count; i++)
            {
                var option = tokens[i].Trim('"');

                if (option.Length < 2 || (!option.StartsWith("-", StringComparison.Ordinal) && !option.StartsWith("@", StringComparison.Ordinal)))
                    return false;

                if (OptionsWithOperand.Contains(option))
                {
                    if (++i >= tokens.Count || tokens[i].StartsWith("-", StringComparison.Ordinal))
                        return false;
                }
            }

            return true;
        }

        public List<JvmArgEntry> MergeAndDeduplicate(List<JvmArgEntry> existing, string bulkText)
        {
            var result = new List<JvmArgEntry>(existing);
            var known = new HashSet<string>(existing.Select(BuildEntry), System.StringComparer.Ordinal);

            foreach (var entry in Parse(bulkText))
            {
                if (known.Add(BuildEntry(entry)))
                    result.Add(entry);
            }

            return result;
        }

    }
}
