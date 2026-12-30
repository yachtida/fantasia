using System.Text;
namespace Dalamud.Game.Text
{
    public enum XivChatType:ushort {Say=10,Party=14,Echo=56}
    public sealed class XivChatEntry
    {
        public XivChatType? Type{get;set;}
        public byte[] MessageBytes{get;set;}=[];
        public byte[] NameBytes{get;set;}=[];
        public bool Silent{get;set;}
    }
}
namespace Dalamud.Plugin.Services
{
    using Dalamud.Game.Text;
    public interface IChatGui
    {
        void Print(XivChatEntry chat);
        void Print(string message,string? tag=null,ushort? tagColor=null);
    }
    public sealed class FakeChatGui:IChatGui
    {
        public List<XivChatEntry> Entries=[];
        public List<string> Texts=>Entries.Select(e=>new UTF8Encoding(false,true).GetString(e.MessageBytes)).ToList();
        public void Print(XivChatEntry chat)
        {
            if(chat.Type!=XivChatType.Echo)throw new Exception("Non-Echo local message");
            Entries.Add(chat);
        }
        public void Print(string message,string? tag=null,ushort? tagColor=null)=>throw new Exception("Configured general channel used");
        public void Clear()=>Entries.Clear();
    }
}
