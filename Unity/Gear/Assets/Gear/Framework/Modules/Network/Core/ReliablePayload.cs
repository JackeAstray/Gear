namespace Gear.Framework.Modules
{
    internal static class ReliablePayload
    {
        internal static byte[] Snapshot(byte[] payload) =>
            payload == null ? System.Array.Empty<byte>() : (byte[])payload.Clone();
    }
}
