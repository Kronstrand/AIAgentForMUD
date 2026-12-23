using System;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Google.GenAI;

namespace TestGeminiAI
{
    class Program
    {

        static async Task Main(string[] args)
        {
            Console.WriteLine("Ok - you are playing a text based RPG. You can navigate my using simple commands like 1, 2 etc. The choices will be precented to you. Just keep your answers simple and play within the confines of the game. Enjoy!");

            
            SocketClient socketClient = new SocketClient(AgentProfile.WitchWithHandsomeHusband);
            await socketClient.StartClient("127.0.0.1", 4123);
            //await socketClient.StartClient("fireandashes.duckdns.org", 4123);

            await socketClient.RecieveLoop();
            
            AI ai = new AI();
            //Console.WriteLine(await ai.GetResponse("Lets role play DnD. We start in a brothel."));
        }
    }
}
