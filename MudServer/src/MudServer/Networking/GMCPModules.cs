namespace MudServer.Networking;

public static class Gmcp
{
    public const string Core_Hello = "Core.Hello";
    public const string Core_Supports_Set = "Core.Supports.Set";
    public const string Core_Goodbye = "Core.Goodbye";
    public const string Client_Subscriptions_List = "Client.Subscriptions.List";

    public const string Char_Login = "Char.Login";
    public const string Char_Name = "Char.Name";
    public const string Char_Vitals = "Char.Vitals";
    public const string Char_Status = "Char.Status";
    public const string Char_MaxStats = "Char.MaxStats";
    public const string Char_Affects = "Char.Affects";

    public const string Entity_Inspect = "Entity.Inspect";

    public const string Room_Info = "Room.Info";
    public const string Room_Map = "Room.Map";
    public const string Room_Exits = "Room.Exits";
    public const string Room_WrongDir = "Room.WrongDir";

    public const string Comm_Channel_Text = "Comm.Channel.Text";
    public const string Comm_Channel_Start = "Comm.Channel.Start";
    public const string Comm_Channel_End = "Comm.Channel.End";

    public const string Inventory_Items = "Inventory.Items";
    public const string Inventory_Item_Add = "Inventory.Item.Add";
    public const string Inventory_Item_Remove = "Inventory.Item.Remove";

    public const string Command_List = "Command.List";
}
