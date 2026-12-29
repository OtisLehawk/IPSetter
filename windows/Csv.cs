using System.Collections.Generic;
using System.Linq;

namespace IPSetter
{
    public static class Csv
    {
        public static string Line(IEnumerable<string> values)
        {
            return string.Join(",", values.Select(v => Field(v)).ToArray()) + "\r\n";
        }

        private static string Field(string value)
        {
            // Names come from devices on the network. A leading quote mark stops a spreadsheet
            // from running one that is written as a formula.
            if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
