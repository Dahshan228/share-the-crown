namespace ThronefallMP.Network.Packets.Game;

// Server -> client: the host's saved run ("continue" data) for a level, in chunks (a string on the wire is limited to
// 64 KB). Whether a run is continued, and from which day, is decided by whichever machine loads its own save when the
// level popup opens, so without this a joined player with a different (or no) save would start a different game.
// Parts == 0 means the host has no saved run for the level.
public class HostMatchSavePacket : BasePacket
{
    public const PacketId PacketID = PacketId.HostMatchSave;
    public const int ChunkSize = 20000;

    public string Level;
    public byte Part;
    public byte Parts;
    public string Text;

    public override PacketId TypeID => PacketID;
    public override Channel Channel => Channel.Game;

    public override void Send(Buffer writer)
    {
        writer.Write(Level);
        writer.Write(Part);
        writer.Write(Parts);
        writer.Write(Text ?? "");
    }

    public override void Receive(Buffer reader)
    {
        Level = reader.ReadString();
        Part = reader.ReadByte();
        Parts = reader.ReadByte();
        Text = reader.ReadString();
    }
}
