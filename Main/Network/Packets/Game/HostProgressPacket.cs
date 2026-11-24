using System.Collections.Generic;

namespace ThronefallMP.Network.Packets.Game;

// Server -> client: the levels the host has beaten. Multiplayer campaign progress follows the host, so a level
// unlocked by beating its prerequisite together is unlocked for everyone, not just on the machine whose player
// happened to press the end-screen button.
public class HostProgressPacket : BasePacket
{
    public const PacketId PacketID = PacketId.HostProgress;

    public List<string> BeatenLevels = new();

    public override PacketId TypeID => PacketID;
    public override Channel Channel => Channel.Game;

    public override void Send(Buffer writer)
    {
        writer.Write((byte)BeatenLevels.Count);
        foreach (var level in BeatenLevels)
        {
            writer.Write(level);
        }
    }

    public override void Receive(Buffer reader)
    {
        var count = reader.ReadByte();
        BeatenLevels.Clear();
        for (var i = 0; i < count; ++i)
        {
            BeatenLevels.Add(reader.ReadString());
        }
    }
}
