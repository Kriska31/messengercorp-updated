using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public static class DatabaseHelper
    {
        public const int MinPasswordLength = 3;

        private static readonly string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "messenger.db");
        private static readonly string connectionString = $"Data Source={dbPath};Version=3;";
        public static string AttachmentsRoot => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "attachments");
        public static string AvatarsRoot => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "avatars");

        public static void InitializeDatabase()
        {
            try
            {
                if (!File.Exists(dbPath))
                    SQLiteConnection.CreateFile(dbPath);

                Directory.CreateDirectory(AttachmentsRoot);
                Directory.CreateDirectory(AvatarsRoot);
                EnsureSchema();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка инициализации БД: {ex.Message}");
            }
        }

        private static void EnsureSchema()
        {
            using (var connection = new SQLiteConnection(connectionString))
            {
                connection.Open();

                using (var cmd = new SQLiteCommand(@"
                    CREATE TABLE IF NOT EXISTS Users (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Username TEXT NOT NULL UNIQUE,
                        FullName TEXT NOT NULL,
                        Department TEXT,
                        AvatarPath TEXT,
                        PasswordHash TEXT,
                        PasswordSalt TEXT,
                        IsOnline INTEGER DEFAULT 0,
                        CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                        LastLoginAt DATETIME
                    );
                    CREATE TABLE IF NOT EXISTS Chats (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL,
                        IsGroup INTEGER NOT NULL DEFAULT 0,
                        CreatedBy INTEGER NOT NULL,
                        CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP
                    );
                    CREATE TABLE IF NOT EXISTS ChatMembers (
                        ChatId INTEGER NOT NULL,
                        UserId INTEGER NOT NULL,
                        JoinedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                        PRIMARY KEY (ChatId, UserId)
                    );
                    CREATE TABLE IF NOT EXISTS Messages (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ChatId INTEGER,
                        SenderId INTEGER NOT NULL,
                        ReceiverId INTEGER,
                        Message TEXT,
                        AttachmentName TEXT,
                        AttachmentRelativePath TEXT,
                        AttachmentType TEXT,
                        AttachmentSize INTEGER DEFAULT 0,
                        Timestamp DATETIME DEFAULT CURRENT_TIMESTAMP,
                        IsRead INTEGER DEFAULT 0
                    );
                    CREATE TABLE IF NOT EXISTS Notifications (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        UserId INTEGER NOT NULL,
                        ChatId INTEGER NOT NULL,
                        MessageId INTEGER NOT NULL,
                        Text TEXT,
                        IsRead INTEGER DEFAULT 0,
                        CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP
                    );", connection))
                {
                    cmd.ExecuteNonQuery();
                }

                EnsureColumn(connection, "Users", "PasswordHash", "TEXT");
                EnsureColumn(connection, "Users", "PasswordSalt", "TEXT");
                EnsureColumn(connection, "Users", "AvatarPath", "TEXT");
                EnsureColumn(connection, "Users", "CreatedAt", "DATETIME");
                EnsureColumn(connection, "Users", "LastLoginAt", "DATETIME");
                EnsureColumn(connection, "Messages", "ChatId", "INTEGER");
                EnsureColumn(connection, "Messages", "AttachmentRelativePath", "TEXT");
                EnsureColumn(connection, "Messages", "AttachmentType", "TEXT");
                EnsureColumn(connection, "Messages", "AttachmentSize", "INTEGER DEFAULT 0");
                EnsureColumn(connection, "Chats", "IsGroup", "INTEGER DEFAULT 0");
                EnsureColumn(connection, "Chats", "AvatarPath", "TEXT");
                using (var backfill = new SQLiteCommand("UPDATE Users SET CreatedAt = @now WHERE CreatedAt IS NULL;", connection))
                {
                    backfill.Parameters.AddWithValue("@now", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    backfill.ExecuteNonQuery();
                }

                using (var idx = new SQLiteCommand(@"
                    CREATE INDEX IF NOT EXISTS idx_users_username ON Users(Username);
                    CREATE INDEX IF NOT EXISTS idx_members_user ON ChatMembers(UserId);
                    CREATE INDEX IF NOT EXISTS idx_messages_chat ON Messages(ChatId, Timestamp);
                    CREATE INDEX IF NOT EXISTS idx_notifications_user_read ON Notifications(UserId, IsRead);", connection))
                {
                    idx.ExecuteNonQuery();
                }

                MigrateLegacyDirectMessages(connection);
                PurgeUsersWithoutCredentials(connection);
            }
        }

        private static void PurgeUsersWithoutCredentials(SQLiteConnection connection)
        {
            try
            {
                using (var delNotif = new SQLiteCommand(@"
                    DELETE FROM Notifications WHERE UserId IN (
                        SELECT Id FROM Users WHERE PasswordHash IS NULL OR trim(PasswordHash)='' OR PasswordSalt IS NULL OR trim(PasswordSalt)='');", connection))
                    delNotif.ExecuteNonQuery();
                using (var delMembers = new SQLiteCommand(@"
                    DELETE FROM ChatMembers WHERE UserId IN (
                        SELECT Id FROM Users WHERE PasswordHash IS NULL OR trim(PasswordHash)='' OR PasswordSalt IS NULL OR trim(PasswordSalt)='');", connection))
                    delMembers.ExecuteNonQuery();
                using (var delMsg = new SQLiteCommand(@"
                    DELETE FROM Messages WHERE SenderId IN (
                        SELECT Id FROM Users WHERE PasswordHash IS NULL OR trim(PasswordHash)='' OR PasswordSalt IS NULL OR trim(PasswordSalt)='');", connection))
                    delMsg.ExecuteNonQuery();
                using (var delUsers = new SQLiteCommand(@"
                    DELETE FROM Users WHERE PasswordHash IS NULL OR trim(PasswordHash)='' OR PasswordSalt IS NULL OR trim(PasswordSalt)='';", connection))
                    delUsers.ExecuteNonQuery();
            }
            catch { }
        }

        public static bool CanLogin(User u)
        {
            return u != null && !string.IsNullOrWhiteSpace(u.PasswordHash) && !string.IsNullOrWhiteSpace(u.PasswordSalt);
        }

        public static List<User> GetUsersWithLogin()
        {
            return GetAllUsers().Where(CanLogin).ToList();
        }

        private static void EnsureColumn(SQLiteConnection connection, string table, string column, string definition)
        {
            using (var cmd = new SQLiteCommand($"PRAGMA table_info({table});", connection))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }

            using (var alter = new SQLiteCommand($"ALTER TABLE {table} ADD COLUMN {column} {definition};", connection))
                alter.ExecuteNonQuery();
        }

        private static void MigrateLegacyDirectMessages(SQLiteConnection connection)
        {
            using (var check = new SQLiteCommand("SELECT COUNT(*) FROM Messages WHERE ChatId IS NULL OR ChatId = 0;", connection))
            {
                if ((long)check.ExecuteScalar() == 0) return;
            }

            using (var select = new SQLiteCommand("SELECT Id, SenderId, ReceiverId FROM Messages WHERE (ChatId IS NULL OR ChatId = 0) AND ReceiverId IS NOT NULL AND ReceiverId > 0;", connection))
            using (var reader = select.ExecuteReader())
            {
                var rows = new List<Tuple<int, int, int>>();
                while (reader.Read())
                    rows.Add(Tuple.Create(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));

                foreach (var row in rows)
                {
                    int chatId = GetOrCreateDirectChat(connection, row.Item2, row.Item3);
                    using (var upd = new SQLiteCommand("UPDATE Messages SET ChatId = @chatId WHERE Id = @id;", connection))
                    {
                        upd.Parameters.AddWithValue("@chatId", chatId);
                        upd.Parameters.AddWithValue("@id", row.Item1);
                        upd.ExecuteNonQuery();
                    }
                }
            }
        }

        private static string CreateSalt()
        {
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        private static string HashPassword(string password, string salt)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes($"{salt}:{password}");
                return Convert.ToBase64String(sha.ComputeHash(bytes));
            }
        }

        public static List<User> GetAllUsers()
        {
            var users = new List<User>();

            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    string query = "SELECT Id, Username, FullName, Department, AvatarPath, PasswordHash, PasswordSalt, IsOnline, CreatedAt, LastLoginAt FROM Users ORDER BY FullName";

                    using (var cmd = new SQLiteCommand(query, connection))
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            users.Add(new User
                            {
                                Id = reader.GetInt32(0),
                                Username = reader.GetString(1),
                                FullName = reader.GetString(2),
                                Department = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                AvatarPath = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                PasswordHash = reader.IsDBNull(5) ? "" : reader.GetString(5),
                                PasswordSalt = reader.IsDBNull(6) ? "" : reader.GetString(6),
                                IsOnline = reader.GetInt32(7) == 1,
                                CreatedAt = reader.IsDBNull(8) ? DateTime.Now : reader.GetDateTime(8),
                                LastLoginAt = reader.IsDBNull(9) ? (DateTime?)null : reader.GetDateTime(9)
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки пользователей: {ex.Message}");
            }

            return users;
        }

        public static User GetUserById(int id)
        {
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand(
                        "SELECT Id, Username, FullName, Department, AvatarPath, PasswordHash, PasswordSalt, IsOnline, CreatedAt, LastLoginAt FROM Users WHERE Id = @id LIMIT 1;", connection))
                    {
                        cmd.Parameters.AddWithValue("@id", id);
                        using (var reader = cmd.ExecuteReader())
                        {
                            if (!reader.Read()) return null;
                            return new User
                            {
                                Id = reader.GetInt32(0),
                                Username = reader.GetString(1),
                                FullName = reader.GetString(2),
                                Department = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                AvatarPath = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                PasswordHash = reader.IsDBNull(5) ? "" : reader.GetString(5),
                                PasswordSalt = reader.IsDBNull(6) ? "" : reader.GetString(6),
                                IsOnline = reader.GetInt32(7) == 1,
                                CreatedAt = reader.IsDBNull(8) ? DateTime.Now : reader.GetDateTime(8),
                                LastLoginAt = reader.IsDBNull(9) ? (DateTime?)null : reader.GetDateTime(9)
                            };
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки пользователя: {ex.Message}");
            }
            return null;
        }

        public static bool CreateUser(string username, string fullName, string department, string password, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(password))
            {
                error = "Логин, имя и пароль обязательны.";
                return false;
            }

            if (password.Trim().Length < MinPasswordLength)
            {
                error = $"Минимальная длина пароля — {MinPasswordLength} символа.";
                return false;
            }

            try
            {
                string salt = CreateSalt();
                string hash = HashPassword(password.Trim(), salt);
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand("INSERT INTO Users (Username, FullName, Department, PasswordHash, PasswordSalt, IsOnline, CreatedAt) VALUES (@u, @f, @d, @h, @s, 0, @c);", connection))
                    {
                        cmd.Parameters.AddWithValue("@u", username.Trim());
                        cmd.Parameters.AddWithValue("@f", fullName.Trim());
                        cmd.Parameters.AddWithValue("@d", (department ?? "").Trim());
                        cmd.Parameters.AddWithValue("@h", hash);
                        cmd.Parameters.AddWithValue("@s", salt);
                        cmd.Parameters.AddWithValue("@c", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (SQLiteException ex) when (ex.ResultCode == SQLiteErrorCode.Constraint)
            {
                error = "Пользователь с таким логином уже существует.";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool ValidateUser(string username, string password, out User user, out string error)
        {
            user = null;
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand("SELECT Id, Username, FullName, Department, PasswordHash, PasswordSalt FROM Users WHERE Username = @u LIMIT 1;", connection))
                    {
                        cmd.Parameters.AddWithValue("@u", username.Trim());
                        using (var reader = cmd.ExecuteReader())
                        {
                            if (!reader.Read())
                            {
                                error = "Пользователь не найден.";
                                return false;
                            }

                            string hash = reader.IsDBNull(4) ? "" : reader.GetString(4);
                            string salt = reader.IsDBNull(5) ? "" : reader.GetString(5);
                            if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(salt) || HashPassword(password, salt) != hash)
                            {
                                error = "Неверный пароль.";
                                return false;
                            }

                            user = new User
                            {
                                Id = reader.GetInt32(0),
                                Username = reader.GetString(1),
                                FullName = reader.GetString(2),
                                Department = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                PasswordHash = hash,
                                PasswordSalt = salt
                            };
                        }
                    }

                    using (var upd = new SQLiteCommand("UPDATE Users SET IsOnline = 1, LastLoginAt = @t WHERE Id = @id;", connection))
                    {
                        upd.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                        upd.Parameters.AddWithValue("@id", user.Id);
                        upd.ExecuteNonQuery();
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void SetUserOffline(int userId)
        {
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand("UPDATE Users SET IsOnline = 0 WHERE Id = @id;", connection))
                    {
                        cmd.Parameters.AddWithValue("@id", userId);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch { }
        }

        private static int GetOrCreateDirectChat(SQLiteConnection connection, int userA, int userB)
        {
            string q = @"
                SELECT c.Id FROM Chats c
                JOIN ChatMembers m1 ON m1.ChatId = c.Id AND m1.UserId = @a
                JOIN ChatMembers m2 ON m2.ChatId = c.Id AND m2.UserId = @b
                WHERE c.IsGroup = 0
                  AND (SELECT COUNT(*) FROM ChatMembers cm WHERE cm.ChatId = c.Id) = 2
                LIMIT 1;";
            using (var cmd = new SQLiteCommand(q, connection))
            {
                cmd.Parameters.AddWithValue("@a", userA);
                cmd.Parameters.AddWithValue("@b", userB);
                var existing = cmd.ExecuteScalar();
                if (existing != null && existing != DBNull.Value)
                    return Convert.ToInt32(existing);
            }

            string name = GetUserNameById(connection, userA) + " / " + GetUserNameById(connection, userB);
            int chatId;
            using (var create = new SQLiteCommand("INSERT INTO Chats (Name, IsGroup, CreatedBy, CreatedAt) VALUES (@n, 0, @c, @t); SELECT last_insert_rowid();", connection))
            {
                create.Parameters.AddWithValue("@n", name);
                create.Parameters.AddWithValue("@c", userA);
                create.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                chatId = Convert.ToInt32((long)create.ExecuteScalar());
            }
            using (var add = new SQLiteCommand("INSERT OR IGNORE INTO ChatMembers (ChatId, UserId, JoinedAt) VALUES (@chatId, @userId, @j);", connection))
            {
                add.Parameters.AddWithValue("@chatId", chatId);
                add.Parameters.AddWithValue("@j", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                add.Parameters.AddWithValue("@userId", userA);
                add.ExecuteNonQuery();
                add.Parameters["@userId"].Value = userB;
                add.ExecuteNonQuery();
            }
            return chatId;
        }

        public static int GetOrCreateDirectChatId(int userA, int userB)
        {
            using (var connection = new SQLiteConnection(connectionString))
            {
                connection.Open();
                return GetOrCreateDirectChat(connection, userA, userB);
            }
        }

        public static void EnsureDirectChatsForUser(int userId)
        {
            using (var connection = new SQLiteConnection(connectionString))
            {
                connection.Open();
                var allUserIds = new List<int>();
                using (var cmd = new SQLiteCommand(@"
                    SELECT Id FROM Users WHERE Id <> @id
                      AND PasswordHash IS NOT NULL AND trim(PasswordHash) <> ''
                      AND PasswordSalt IS NOT NULL AND trim(PasswordSalt) <> '';", connection))
                {
                    cmd.Parameters.AddWithValue("@id", userId);
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) allUserIds.Add(r.GetInt32(0));
                }

                foreach (var otherId in allUserIds)
                    GetOrCreateDirectChat(connection, userId, otherId);
            }
        }

        public static bool UpdateUserAvatar(int userId, string avatarRelativePath, out string error)
        {
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand("UPDATE Users SET AvatarPath = @path WHERE Id = @id;", connection))
                    {
                        cmd.Parameters.AddWithValue("@path", avatarRelativePath ?? "");
                        cmd.Parameters.AddWithValue("@id", userId);
                        cmd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool UpdateUserProfile(int userId, string fullName, string department, int actorUserId, out string error)
        {
            error = "";
            if (userId != actorUserId)
            {
                error = "Можно изменять только свой профиль.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(fullName))
            {
                error = "Укажите полное имя.";
                return false;
            }

            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand(
                        "UPDATE Users SET FullName=@f, Department=@d WHERE Id=@id;", connection))
                    {
                        cmd.Parameters.AddWithValue("@f", fullName.Trim());
                        cmd.Parameters.AddWithValue("@d", (department ?? "").Trim());
                        cmd.Parameters.AddWithValue("@id", userId);
                        cmd.ExecuteNonQuery();
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool UpdateChatAvatar(int chatId, int requesterUserId, string avatarRelativePath, out string error)
        {
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var chk = new SQLiteCommand("SELECT CreatedBy FROM Chats WHERE Id=@id AND IsGroup=1;", connection))
                    {
                        chk.Parameters.AddWithValue("@id", chatId);
                        var v = chk.ExecuteScalar();
                        if (v == null || v == DBNull.Value)
                        {
                            error = "Группа не найдена.";
                            return false;
                        }
                        if (Convert.ToInt32(v) != requesterUserId)
                        {
                            error = "Только создатель может менять аватар группы.";
                            return false;
                        }
                    }
                    using (var upd = new SQLiteCommand("UPDATE Chats SET AvatarPath = @path WHERE Id = @id;", connection))
                    {
                        upd.Parameters.AddWithValue("@path", avatarRelativePath ?? "");
                        upd.Parameters.AddWithValue("@id", chatId);
                        upd.ExecuteNonQuery();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool DeleteGroupChat(int chatId, int requesterUserId, out string error)
        {
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var chk = new SQLiteCommand("SELECT IsGroup, CreatedBy FROM Chats WHERE Id=@id;", connection))
                    {
                        chk.Parameters.AddWithValue("@id", chatId);
                        using (var r = chk.ExecuteReader())
                        {
                            if (!r.Read())
                            {
                                error = "Чат не найден.";
                                return false;
                            }
                            if (Convert.ToInt32(r[0]) != 1)
                            {
                                error = "Можно удалить только групповой чат.";
                                return false;
                            }
                            if (Convert.ToInt32(r[1]) != requesterUserId)
                            {
                                error = "Удалить группу может только её создатель.";
                                return false;
                            }
                        }
                    }

                    using (var d = new SQLiteCommand("DELETE FROM Notifications WHERE ChatId=@id;", connection))
                    {
                        d.Parameters.AddWithValue("@id", chatId);
                        d.ExecuteNonQuery();
                    }
                    using (var d = new SQLiteCommand("DELETE FROM Messages WHERE ChatId=@id;", connection))
                    {
                        d.Parameters.AddWithValue("@id", chatId);
                        d.ExecuteNonQuery();
                    }
                    using (var d = new SQLiteCommand("DELETE FROM ChatMembers WHERE ChatId=@id;", connection))
                    {
                        d.Parameters.AddWithValue("@id", chatId);
                        d.ExecuteNonQuery();
                    }
                    using (var d = new SQLiteCommand("DELETE FROM Chats WHERE Id=@id;", connection))
                    {
                        d.Parameters.AddWithValue("@id", chatId);
                        d.ExecuteNonQuery();
                    }
                }

                string attachDir = Path.Combine(AttachmentsRoot, chatId.ToString());
                try
                {
                    if (Directory.Exists(attachDir))
                        Directory.Delete(attachDir, true);
                }
                catch { }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Удаляет пользователя и связанные данные. Доступно только учётной записи с логином admin.</summary>
        public static bool DeleteUserAccountByAdmin(int targetUserId, int adminUserId, out string error)
        {
            error = "";
            var admin = GetUserById(adminUserId);
            if (admin == null || !string.Equals(admin.Username, "admin", StringComparison.OrdinalIgnoreCase))
            {
                error = "Доступно только администратору.";
                return false;
            }

            var target = GetUserById(targetUserId);
            if (target == null)
            {
                error = "Пользователь не найден.";
                return false;
            }

            if (string.Equals(target.Username, "admin", StringComparison.OrdinalIgnoreCase))
            {
                error = "Учётную запись администратора нельзя удалить.";
                return false;
            }

            if (targetUserId == adminUserId)
            {
                error = "Нельзя удалить свою учётную запись.";
                return false;
            }

            var directChatIds = new List<int>();
            var groupIds = new List<int>();

            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var tx = connection.BeginTransaction())
                    {
                        using (var listDirect = new SQLiteCommand(@"
                            SELECT c.Id FROM Chats c
                            WHERE c.IsGroup = 0
                              AND EXISTS (SELECT 1 FROM ChatMembers WHERE ChatId = c.Id AND UserId = @uid)
                              AND (SELECT COUNT(*) FROM ChatMembers WHERE ChatId = c.Id) = 2;", connection, tx))
                        {
                            listDirect.Parameters.AddWithValue("@uid", targetUserId);
                            using (var r = listDirect.ExecuteReader())
                                while (r.Read()) directChatIds.Add(r.GetInt32(0));
                        }

                        using (var listGroups = new SQLiteCommand(
                            "SELECT Id FROM Chats WHERE IsGroup = 1 AND CreatedBy = @uid;", connection, tx))
                        {
                            listGroups.Parameters.AddWithValue("@uid", targetUserId);
                            using (var r = listGroups.ExecuteReader())
                                while (r.Read()) groupIds.Add(r.GetInt32(0));
                        }

                        using (var cmd = new SQLiteCommand("DELETE FROM Notifications WHERE UserId = @uid;", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            cmd.ExecuteNonQuery();
                        }

                        using (var cmd = new SQLiteCommand(
                            "DELETE FROM Notifications WHERE MessageId IN (SELECT Id FROM Messages WHERE SenderId = @uid);", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            cmd.ExecuteNonQuery();
                        }

                        foreach (int cid in directChatIds)
                        {
                            using (var d = new SQLiteCommand("DELETE FROM Notifications WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", cid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM Messages WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", cid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM ChatMembers WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", cid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM Chats WHERE Id=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", cid);
                                d.ExecuteNonQuery();
                            }
                        }

                        foreach (int gid in groupIds)
                        {
                            using (var d = new SQLiteCommand("DELETE FROM Notifications WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", gid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM Messages WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", gid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM ChatMembers WHERE ChatId=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", gid);
                                d.ExecuteNonQuery();
                            }
                            using (var d = new SQLiteCommand("DELETE FROM Chats WHERE Id=@id;", connection, tx))
                            {
                                d.Parameters.AddWithValue("@id", gid);
                                d.ExecuteNonQuery();
                            }
                        }

                        using (var cmd = new SQLiteCommand(
                            "DELETE FROM Notifications WHERE MessageId IN (SELECT Id FROM Messages WHERE SenderId = @uid);", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            cmd.ExecuteNonQuery();
                        }

                        using (var cmd = new SQLiteCommand("DELETE FROM Messages WHERE SenderId = @uid;", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            cmd.ExecuteNonQuery();
                        }

                        using (var cmd = new SQLiteCommand("DELETE FROM ChatMembers WHERE UserId = @uid;", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            cmd.ExecuteNonQuery();
                        }

                        using (var cmd = new SQLiteCommand("DELETE FROM Users WHERE Id = @uid;", connection, tx))
                        {
                            cmd.Parameters.AddWithValue("@uid", targetUserId);
                            if (cmd.ExecuteNonQuery() == 0)
                            {
                                error = "Не удалось удалить пользователя.";
                                tx.Rollback();
                                return false;
                            }
                        }

                        tx.Commit();
                    }
                }

                foreach (int cid in directChatIds)
                {
                    try
                    {
                        string dir = Path.Combine(AttachmentsRoot, cid.ToString());
                        if (Directory.Exists(dir))
                            Directory.Delete(dir, true);
                    }
                    catch { }
                }

                foreach (int gid in groupIds)
                {
                    try
                    {
                        string dir = Path.Combine(AttachmentsRoot, gid.ToString());
                        if (Directory.Exists(dir))
                            Directory.Delete(dir, true);
                    }
                    catch { }
                }

                try
                {
                    if (!string.IsNullOrWhiteSpace(target.AvatarPath))
                    {
                        string abs = Path.IsPathRooted(target.AvatarPath)
                            ? target.AvatarPath
                            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, target.AvatarPath);
                        if (File.Exists(abs))
                            File.Delete(abs);
                    }
                }
                catch { }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static int ResolveReceiverIdForInsert(SQLiteConnection connection, int chatId, int senderId)
        {
            using (var cmd = new SQLiteCommand("SELECT IsGroup FROM Chats WHERE Id = @id;", connection))
            {
                cmd.Parameters.AddWithValue("@id", chatId);
                var v = cmd.ExecuteScalar();
                if (v != null && Convert.ToInt32(v) == 1)
                    return 0;
            }
            using (var cmd = new SQLiteCommand("SELECT UserId FROM ChatMembers WHERE ChatId = @c AND UserId <> @s LIMIT 1;", connection))
            {
                cmd.Parameters.AddWithValue("@c", chatId);
                cmd.Parameters.AddWithValue("@s", senderId);
                var r = cmd.ExecuteScalar();
                return r == null ? 0 : Convert.ToInt32(r);
            }
        }

        private static string GetUserNameById(SQLiteConnection connection, int id)
        {
            using (var cmd = new SQLiteCommand("SELECT FullName FROM Users WHERE Id=@id;", connection))
            {
                cmd.Parameters.AddWithValue("@id", id);
                var v = cmd.ExecuteScalar();
                return v == null ? $"User{id}" : v.ToString();
            }
        }

        public static List<ChatListItem> GetUserChats(int userId)
        {
            var chats = new List<ChatListItem>();

            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();

                    string query = @"
                        SELECT c.Id, c.Name, c.IsGroup,
                               IFNULL(SUM(CASE WHEN m.IsRead = 0 AND m.SenderId <> @userId THEN 1 ELSE 0 END), 0) AS UnreadCount
                        FROM Chats c
                        JOIN ChatMembers cm ON cm.ChatId = c.Id AND cm.UserId = @userId
                        LEFT JOIN Messages m ON m.ChatId = c.Id
                        GROUP BY c.Id, c.Name, c.IsGroup
                        ORDER BY c.IsGroup DESC, c.Name;";
                    using (var cmd = new SQLiteCommand(query, connection))
                    {
                        cmd.Parameters.AddWithValue("@userId", userId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                chats.Add(new ChatListItem
                                {
                                    ChatId = reader.GetInt32(0),
                                    ChatName = reader.GetString(1),
                                    IsGroup = !reader.IsDBNull(2) && Convert.ToInt32(reader.GetValue(2)) != 0,
                                    UnreadCount = reader.GetInt32(3)
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки чатов: {ex.Message}");
            }

            return chats;
        }

        public static List<ChatListItem> GetUserGroupChats(int userId)
        {
            var chats = new List<ChatListItem>();
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    string query = @"
                        SELECT c.Id, c.Name, c.IsGroup, c.CreatedBy, IFNULL(c.AvatarPath,''),
                               IFNULL(SUM(CASE WHEN m.IsRead = 0 AND m.SenderId <> @userId THEN 1 ELSE 0 END), 0) AS UnreadCount
                        FROM Chats c
                        JOIN ChatMembers cm ON cm.ChatId = c.Id AND cm.UserId = @userId
                        LEFT JOIN Messages m ON m.ChatId = c.Id
                        WHERE c.IsGroup = 1
                        GROUP BY c.Id, c.Name, c.IsGroup, c.CreatedBy, c.AvatarPath
                        ORDER BY c.Name;";
                    using (var cmd = new SQLiteCommand(query, connection))
                    {
                        cmd.Parameters.AddWithValue("@userId", userId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                chats.Add(new ChatListItem
                                {
                                    ChatId = reader.GetInt32(0),
                                    ChatName = reader.GetString(1),
                                    IsGroup = true,
                                    CreatedBy = reader.GetInt32(3),
                                    AvatarPath = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                    UnreadCount = reader.GetInt32(5)
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки групповых чатов: {ex.Message}");
            }
            return chats;
        }

        public static List<Message> GetMessagesByChat(int chatId, int viewerUserId)
        {
            var messages = new List<Message>();
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    string query = @"
                        SELECT m.Id, m.ChatId, m.SenderId, m.Message, m.AttachmentName, m.AttachmentRelativePath,
                               m.AttachmentType, m.AttachmentSize, m.Timestamp, m.IsRead, u.FullName
                        FROM Messages m
                        LEFT JOIN Users u ON u.Id = m.SenderId
                        WHERE m.ChatId = @chatId
                          AND EXISTS (SELECT 1 FROM ChatMembers cm WHERE cm.ChatId = @chatId AND cm.UserId = @viewer)
                          AND (
                                EXISTS (SELECT 1 FROM Chats c WHERE c.Id = @chatId AND c.IsGroup = 1)
                                OR EXISTS (
                                    SELECT 1 FROM Chats c
                                    WHERE c.Id = @chatId
                                      AND c.IsGroup = 0
                                      AND (SELECT COUNT(*) FROM ChatMembers cm2 WHERE cm2.ChatId = @chatId) = 2
                                )
                              )
                        ORDER BY m.Timestamp;";
                    using (var cmd = new SQLiteCommand(query, connection))
                    {
                        cmd.Parameters.AddWithValue("@chatId", chatId);
                        cmd.Parameters.AddWithValue("@viewer", viewerUserId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                messages.Add(new Message
                                {
                                    Id = reader.GetInt32(0),
                                    ChatId = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                                    SenderId = reader.GetInt32(2),
                                    Content = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                    AttachmentName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                    AttachmentRelativePath = reader.IsDBNull(5) ? "" : reader.GetString(5),
                                    AttachmentType = reader.IsDBNull(6) ? "" : reader.GetString(6),
                                    AttachmentSize = reader.IsDBNull(7) ? 0 : reader.GetInt64(7),
                                    Timestamp = reader.GetDateTime(8),
                                    IsRead = reader.GetInt32(9) == 1,
                                    SenderName = reader.IsDBNull(10) ? "" : reader.GetString(10)
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки сообщений: {ex.Message}");
            }

            return messages;
        }

        public static int SendMessage(int chatId, int senderId, string content, string attachmentName, string attachmentRelativePath, string attachmentType, long attachmentSize)
        {
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var mem = new SQLiteCommand("SELECT 1 FROM ChatMembers WHERE ChatId=@c AND UserId=@u LIMIT 1;", connection))
                    {
                        mem.Parameters.AddWithValue("@c", chatId);
                        mem.Parameters.AddWithValue("@u", senderId);
                        if (mem.ExecuteScalar() == null)
                            return 0;
                    }
                    using (var valid = new SQLiteCommand(@"
                        SELECT CASE
                            WHEN c.IsGroup = 1 THEN 1
                            WHEN c.IsGroup = 0 AND (SELECT COUNT(*) FROM ChatMembers cm WHERE cm.ChatId = c.Id) = 2 THEN 1
                            ELSE 0
                        END
                        FROM Chats c
                        WHERE c.Id = @chatId;", connection))
                    {
                        valid.Parameters.AddWithValue("@chatId", chatId);
                        var ok = valid.ExecuteScalar();
                        if (ok == null || Convert.ToInt32(ok) != 1)
                            return 0;
                    }
                    int receiverId = ResolveReceiverIdForInsert(connection, chatId, senderId);
                    string query = @"INSERT INTO Messages
                        (ChatId, SenderId, ReceiverId, Message, AttachmentName, AttachmentRelativePath, AttachmentType, AttachmentSize, Timestamp)
                        VALUES (@chatId, @senderId, @receiverId, @message, @attachmentName, @attachmentRelativePath, @attachmentType, @attachmentSize, @timestamp);
                        SELECT last_insert_rowid();";

                    using (var cmd = new SQLiteCommand(query, connection))
                    {
                        cmd.Parameters.AddWithValue("@chatId", chatId);
                        cmd.Parameters.AddWithValue("@senderId", senderId);
                        cmd.Parameters.AddWithValue("@receiverId", receiverId);
                        cmd.Parameters.AddWithValue("@message", content ?? "");
                        cmd.Parameters.AddWithValue("@attachmentName", attachmentName ?? "");
                        cmd.Parameters.AddWithValue("@attachmentRelativePath", attachmentRelativePath ?? "");
                        cmd.Parameters.AddWithValue("@attachmentType", attachmentType ?? "");
                        cmd.Parameters.AddWithValue("@attachmentSize", attachmentSize);
                        cmd.Parameters.AddWithValue("@timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

                        int messageId = Convert.ToInt32((long)cmd.ExecuteScalar());
                        CreateNotificationsForMessage(connection, chatId, senderId, messageId, content);
                        return messageId;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка отправки сообщения: {ex.Message}");
                return 0;
            }
        }

        private static void CreateNotificationsForMessage(SQLiteConnection connection, int chatId, int senderId, int messageId, string content)
        {
            string text = string.IsNullOrWhiteSpace(content) ? "Новое вложение" : content;
            using (var users = new SQLiteCommand("SELECT UserId FROM ChatMembers WHERE ChatId = @chatId AND UserId <> @senderId;", connection))
            {
                users.Parameters.AddWithValue("@chatId", chatId);
                users.Parameters.AddWithValue("@senderId", senderId);
                using (var r = users.ExecuteReader())
                {
                    var recipients = new List<int>();
                    while (r.Read()) recipients.Add(r.GetInt32(0));
                    foreach (var recipient in recipients)
                    {
                        using (var ins = new SQLiteCommand("INSERT INTO Notifications (UserId, ChatId, MessageId, Text, IsRead, CreatedAt) VALUES (@u, @c, @m, @t, 0, @d);", connection))
                        {
                            ins.Parameters.AddWithValue("@u", recipient);
                            ins.Parameters.AddWithValue("@c", chatId);
                            ins.Parameters.AddWithValue("@m", messageId);
                            ins.Parameters.AddWithValue("@t", text);
                            ins.Parameters.AddWithValue("@d", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                            ins.ExecuteNonQuery();
                        }
                    }
                }
            }
        }

        public static bool CreateChat(string chatName, bool isGroup, int createdBy, IEnumerable<int> memberIds, out string error)
        {
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    var members = memberIds?.Distinct().ToList() ?? new List<int>();
                    if (!members.Contains(createdBy)) members.Add(createdBy);
                    if (members.Count < 2)
                    {
                        error = "Для чата нужно минимум 2 участника.";
                        return false;
                    }
                    string name = chatName;
                    if (!isGroup)
                    {
                        var other = members.First(x => x != createdBy);
                        name = GetUserNameById(connection, other);
                    }
                    else if (string.IsNullOrWhiteSpace(name))
                    {
                        error = "Введите название группы.";
                        return false;
                    }

                    int chatId;
                    using (var create = new SQLiteCommand("INSERT INTO Chats (Name, IsGroup, CreatedBy, CreatedAt) VALUES (@n, @g, @c, @t); SELECT last_insert_rowid();", connection))
                    {
                        create.Parameters.AddWithValue("@n", name.Trim());
                        create.Parameters.AddWithValue("@g", isGroup ? 1 : 0);
                        create.Parameters.AddWithValue("@c", createdBy);
                        create.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                        chatId = Convert.ToInt32((long)create.ExecuteScalar());
                    }

                    foreach (var userId in members)
                    {
                        using (var add = new SQLiteCommand("INSERT INTO ChatMembers (ChatId, UserId, JoinedAt) VALUES (@chatId, @userId, @joined);", connection))
                        {
                            add.Parameters.AddWithValue("@chatId", chatId);
                            add.Parameters.AddWithValue("@userId", userId);
                            add.Parameters.AddWithValue("@joined", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                            add.ExecuteNonQuery();
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void MarkChatAsRead(int chatId, int userId)
        {
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    using (var cmd = new SQLiteCommand("UPDATE Messages SET IsRead = 1 WHERE ChatId = @chatId AND SenderId <> @userId AND IsRead = 0;", connection))
                    {
                        cmd.Parameters.AddWithValue("@chatId", chatId);
                        cmd.Parameters.AddWithValue("@userId", userId);
                        cmd.ExecuteNonQuery();
                    }
                    using (var notif = new SQLiteCommand("UPDATE Notifications SET IsRead = 1 WHERE ChatId = @chatId AND UserId = @userId AND IsRead = 0;", connection))
                    {
                        notif.Parameters.AddWithValue("@chatId", chatId);
                        notif.Parameters.AddWithValue("@userId", userId);
                        notif.ExecuteNonQuery();
                    }
                }
            }
            catch { }
        }

        public static int GetUnreadNotificationCount(int userId)
        {
            using (var connection = new SQLiteConnection(connectionString))
            {
                connection.Open();
                using (var cmd = new SQLiteCommand("SELECT IFNULL(COUNT(*),0) FROM Notifications WHERE UserId=@u AND IsRead=0;", connection))
                {
                    cmd.Parameters.AddWithValue("@u", userId);
                    return Convert.ToInt32((long)cmd.ExecuteScalar());
                }
            }
        }

        public static DataTable GetChatStats(DateTime fromDate, DateTime toDate)
        {
            var table = new DataTable();
            using (var connection = new SQLiteConnection(connectionString))
            {
                connection.Open();
                string q = @"
                    SELECT c.Name AS ChatName,
                           COUNT(m.Id) AS MessageCount,
                           SUM(CASE WHEN IFNULL(m.AttachmentRelativePath, '') <> '' THEN 1 ELSE 0 END) AS AttachmentCount,
                           COUNT(DISTINCT m.SenderId) AS ActiveUsers
                    FROM Chats c
                    LEFT JOIN Messages m ON m.ChatId = c.Id AND m.Timestamp BETWEEN @fromDate AND @toDate
                    GROUP BY c.Id, c.Name
                    ORDER BY MessageCount DESC, c.Name;";
                using (var da = new SQLiteDataAdapter(q, connection))
                {
                    da.SelectCommand.Parameters.AddWithValue("@fromDate", fromDate.ToString("yyyy-MM-dd 00:00:00"));
                    da.SelectCommand.Parameters.AddWithValue("@toDate", toDate.ToString("yyyy-MM-dd 23:59:59"));
                    da.Fill(table);
                }
            }
            return table;
        }

        public static bool DeleteMessage(int messageId, int requesterId, out string error)
        {
            error = "";
            try
            {
                using (var connection = new SQLiteConnection(connectionString))
                {
                    connection.Open();
                    string query = "DELETE FROM Messages WHERE Id = @messageId AND SenderId = @requesterId";
                    using (var cmd = new SQLiteCommand(query, connection))
                    {
                        cmd.Parameters.AddWithValue("@messageId", messageId);
                        cmd.Parameters.AddWithValue("@requesterId", requesterId);
                        int affected = cmd.ExecuteNonQuery();
                        if (affected == 0)
                        {
                            error = "Можно удалять только свои сообщения.";
                            return false;
                        }
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}