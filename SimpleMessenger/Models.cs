using System;

namespace SimpleMessenger
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string FullName { get; set; }
        public string Department { get; set; }
        public string AvatarPath { get; set; }
        public string PasswordHash { get; set; }
        public string PasswordSalt { get; set; }
        public bool IsOnline { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }

        public override string ToString()
        {
            return IsOnline ? $"{FullName} (в сети)" : FullName;
        }
    }

    public class Message
    {
        public int Id { get; set; }
        public int ChatId { get; set; }
        public int SenderId { get; set; }
        public string Content { get; set; }
        public string AttachmentName { get; set; }
        public string AttachmentRelativePath { get; set; }
        public string AttachmentType { get; set; }
        public long AttachmentSize { get; set; }
        public DateTime Timestamp { get; set; }
        public bool IsRead { get; set; }
        public string SenderName { get; set; }

        public bool HasAttachment => !string.IsNullOrWhiteSpace(AttachmentRelativePath);
    }

    public class Chat
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public bool IsGroup { get; set; }
        public int CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }

        public override string ToString()
        {
            return IsGroup ? $"Группа: {Name}" : Name;
        }
    }

    public class ChatListItem
    {
        public int ChatId { get; set; }
        public string ChatName { get; set; }
        public bool IsGroup { get; set; }
        public int UnreadCount { get; set; }
        public int CreatedBy { get; set; }
        public string AvatarPath { get; set; }

        public override string ToString()
        {
            string name = IsGroup ? $"Группа · {ChatName}" : ChatName;
            return UnreadCount > 0 ? $"{name} ({UnreadCount})" : name;
        }
    }

    public class ChatReportItem
    {
        public string ChatName { get; set; }
        public int MessageCount { get; set; }
        public int AttachmentCount { get; set; }
        public int ActiveUsers { get; set; }
    }
}
