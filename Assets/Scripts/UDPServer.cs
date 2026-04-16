using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

public class UDPServer : MonoBehaviour
{
    private static UdpClient udpServer;
    private static IPEndPoint remoteEndPoint;
    private static bool espConnected = false;
    public static event Action<TileSystem> OnTileSystemReceived;
    private Queue<TileSystem> mainThreadQueue = new Queue<TileSystem>();

    private void Start()
    {
        // Start the UDP server on port 5555
        StartUDPServer(5555);
    }

    private void Update()
    {
        while (mainThreadQueue.Count > 0)
            OnTileSystemReceived?.Invoke(mainThreadQueue.Dequeue());
    }

    private void StartUDPServer(int port)
    {
        udpServer = new UdpClient(port);
        remoteEndPoint = new IPEndPoint(IPAddress.Any, port);

        Debug.Log("Server started. Waiting for messages...");

        // Start receiving data asynchronously
        udpServer.BeginReceive(ReceiveData, null);
    }

    private void ReceiveData(IAsyncResult result)
    {
        byte[] receivedBytes = udpServer.EndReceive(result, ref remoteEndPoint);
        espConnected = true;

        if (receivedBytes.Length >= 9 * 72)
            mainThreadQueue.Enqueue(TileSystem.FromBytes(receivedBytes));
        else
            Debug.LogWarning($"Received undersized packet: {receivedBytes.Length} bytes, expected {9 * 72}");

        udpServer.BeginReceive(ReceiveData, null);
    }

    public static void SendData(byte[] data)
    {
        // If we haven't recieved a packet then the end point is undefined
        if (!espConnected) return;

        udpServer.Send(data, data.Length, remoteEndPoint);

        Debug.Log("Sent to client");
    }

    void OnDestroy() 
    {
        udpServer.Close();
    }
}

public enum TileMode : byte
{
    MASTER = 0,
    SLAVE = 1,
    CHARGING = 2,
    WORKING = 3
}

public enum TileTopType : byte
{
    NONE = 0,
    BBUTT = 1,
    LBUTTS = 2,
    JOYSTICK = 3,
    PEGBOARD = 4
}

public enum TileCommandType : byte
{
    INIT = 0,
    SET_COLOR = 1,
}

public class TLVPacket
{
    public TileTopType Type;
    public byte Length;
    public byte[] Value = new byte[64];
}

public class TileCommandPacket
{
    public byte tile_id;
    public TileCommandType Type;
    public byte Length; 
    public byte[] Value = new byte[64];
}

public class TileState
{
    public byte MyId;
    public byte[] Neighbours = new byte[4];
    public TileMode Mode;
    public TLVPacket Tiletop = new TLVPacket();

    public static TileState FromBytes(byte[] data)
    {
        TileState tile = new TileState();
        int i = 0;

        tile.MyId = data[i++];

        for (int n = 0; n < 4; n++)
            tile.Neighbours[n] = data[i++];

        tile.Mode = (TileMode)data[i++];

        tile.Tiletop.Type   = (TileTopType)data[i++];
        tile.Tiletop.Length = data[i++];

        Array.Copy(data, i, tile.Tiletop.Value, 0, 64);

        return tile;
    }
}

public class TileSystem
{
    public TileState[] Tiles = new TileState[9];

    public static TileSystem FromBytes(byte[] data)
    {
        TileSystem system = new TileSystem();
        int i = 0;

        for (int t = 0; t < 9; t++)
        {
            TileState tile = new TileState();

            tile.MyId = data[i++];

            for (int n = 0; n < 4; n++)
                tile.Neighbours[n] = data[i++];

            tile.Mode = (TileMode)data[i++];

            tile.Tiletop.Type   = (TileTopType)data[i++];
            tile.Tiletop.Length = data[i++];

            Array.Copy(data, i, tile.Tiletop.Value, 0, 64);
            i += 64;

            system.Tiles[t] = tile;
            Debug.Log($"[TileSystem] Tile {t+1} | ID: {tile.MyId} | Mode: {tile.Mode} | Neighbours: [{string.Join(",", tile.Neighbours)}] | Tiletop: {tile.Tiletop.Type} | Value[0]: {tile.Tiletop.Value[0]}");
        }

        return system;
    }
}