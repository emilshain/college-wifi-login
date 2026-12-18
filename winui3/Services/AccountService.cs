using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CollegeWifiLogin.Models;

namespace CollegeWifiLogin.Services
{
    public static class AccountService
    {
        private static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CollegeWifiLogin", "accounts.csv");

        public static List<Account> Load()
        {
            var list = new List<Account>();
            if (!File.Exists(FilePath)) return list;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split(',', 2);
                if (parts.Length < 2) continue;
                if (parts[0].Trim().Equals("username", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new Account { Username = parts[0].Trim(), Password = parts[1] });
            }
            return list;
        }

        public static void Save(List<Account> accounts)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var lines = new List<string> { "username,password" };
            foreach (var a in accounts)
                lines.Add($"{a.Username},{a.Password}");
            File.WriteAllLines(FilePath, lines);
        }
    }
}