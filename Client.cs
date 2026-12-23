using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using OpenAI.Audio;
using static Google.Apis.Requests.BatchRequest;

namespace TestGeminiAI
{
    public class SocketClient
    {
        private ClientWebSocket socket;
        public bool awaitingInput = false;
        public string context = "";
        private string agentPlan = "PURPOSE: Build wealth and become financially secure.\nLEAD: Find a legitimate, practical source of income or valuable resources.\nLEAD STATUS: Open.\nNEXT STEP: Use the current situation and available actions to identify a useful opportunity.\nRECENT ATTEMPTS: None yet.\nSOCIAL: No active conversation.";
        public string lastChoice = "";
        public bool error = false;

        public AI ai = new AI();

        public SocketClient()
        {
            socket = new ClientWebSocket();
            
        }

        public void AddContext(string moreContext)
        {
            moreContext = moreContext + "\n";
            Console.WriteLine(moreContext);
            context += moreContext;
            int maxContextLength = 2000;
            context = context.Length <= maxContextLength ? context : context.Substring(context.Length - maxContextLength);
        }
        public async Task StartClient(string serverIp, int serverPort)
        {

            try
            {
                var uri = new Uri($"ws://{serverIp}:{serverPort}/ws");
                await socket.ConnectAsync(uri, CancellationToken.None);
                Console.WriteLine($"Connected to the server at {uri}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Exception: {ex.Message}");
            }
        }

        public async Task SendAsync(string messageToSend)
        {
            if (socket.State != WebSocketState.Open)
                return;

            byte[] messageBytes = Encoding.ASCII.GetBytes(messageToSend);
            await socket.SendAsync(new ArraySegment<byte>(messageBytes), WebSocketMessageType.Text, true, CancellationToken.None);
            //Console.WriteLine("Sent to server: " + messageToSend);
        }

        public async Task<int> ReceiveAsyncWithSocket(byte[] buffer)
        {
            if (socket.State != WebSocketState.Open)
                return 0;

            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return 0;
            }

            return result.Count;
        }

        public void Dispose()
        {
            if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
            {
                socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None).Wait();
            }
            socket.Dispose();
            Console.WriteLine("WebSocket closed.");
        }

        public async Task ReceiveAsync()
        {
            string end = "$[end]";
            string inputOk = "$[validinput]";
            string inputInvalid = "$[invalid]";
            string choice = "$[choice]";
            string cancel = "$[cancel]";
            string receivedMessageBuffer = "";
            string completedMessage = "";           
            while (true)
            {
                while (!receivedMessageBuffer.Contains(end))
                {
                    byte[] buffer = new byte[1024];
                    int received = 0;
                    try
                    {
                        received = await ReceiveAsyncWithSocket(buffer);
                        //Console.WriteLine($"received {received}");
                        // Use 'received' here as needed
                    }
                    catch (WebSocketException wsex)
                    {
                        Console.WriteLine($"WebSocketException caught: {wsex.Message}");
                        // Handle websocket-specific errors here, e.g. reconnect or cleanup
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Unexpected exception caught: {ex.Message}");
                        // Handle other exceptions here
                    }
                    if (received == 0)
                    {
                        Console.WriteLine("Connection killed by server.");
                        Dispose();
                        return;
                    }
                    receivedMessageBuffer += Encoding.ASCII.GetString(buffer, 0, received);
                }

                int endIndex = receivedMessageBuffer.IndexOf(end);

                if (endIndex + end.Length == receivedMessageBuffer.Length)
                {
                    completedMessage = receivedMessageBuffer.Substring(0, receivedMessageBuffer.Length - end.Length);
                    receivedMessageBuffer = "";
                }
                else
                {
                    completedMessage = receivedMessageBuffer.Substring(0, endIndex);
                    receivedMessageBuffer = receivedMessageBuffer.Substring(endIndex + end.Length);
                }

                if (completedMessage == inputOk)
                {
                    awaitingInput = false;
                    //Console.WriteLine("Input ok!");
                }
                else if (completedMessage == inputInvalid)
                {
                    AddContext("Invalid Input");
                    AddContext(lastChoice);
                    awaitingInput = true;
                    error = true;
                }
                else if (completedMessage == choice)
                {
                    awaitingInput = true;
                }
                else if (completedMessage == cancel)
                {
                    awaitingInput = false;
                    //gameController.NegateActiveMove(); //what if the object hasn't been added yet, how to avoid that it is added?
                }
                else
                {
                    if (completedMessage.Contains("$[pm]"))
                    {
                        completedMessage = completedMessage.Replace("$[pm]", "");
                        completedMessage = completedMessage.Replace("$[pmend]", "");
                        lastChoice = completedMessage;
                        AddContext(completedMessage);
                        awaitingInput = true;

                    }
                    else
                    {
                        AddContext(completedMessage);
                    }

                }

                //Console.WriteLine($"Message received from the server: {completedMessage}");
                if (receivedMessageBuffer == "")
                    return;

            }
        }
        public async Task RecieveLoop()
        {
            bool awaiting = false;
            bool shouldReflect = false;
            while (true)
            {
                if (!awaiting)
                {
                    awaiting = true;
                    await ReceiveAsync();
                    awaiting = false;

                    var delayMs = 4500;
                    

                    if (shouldReflect)
                    {
                        await Task.Delay(delayMs);

                        string reflectionPrompt = context + "\n\nCURRENT PLAN:\n" + agentPlan +
                            "\n\nYou are updating your private plan as the player character. Use only established events and outcomes above. " +
                            "Keep a purpose that can span multiple scenes; do not replace it just because the room or action menu changed. " +
                            "Your chosen long-term purpose is to build wealth and become financially secure. Keep this purpose across scenes unless it is completed, clearly blocked, overtaken by an urgent event, or the story gives strong reason to change it. " +
                            "Prefer legitimate, sustainable ways to gain money, useful goods, or valuable opportunities. Do not assume the character wants to steal, defraud, or take reckless risks. " +
                            "Track: PURPOSE (the broad aim), LEAD (one specific opportunity), LEAD STATUS (Open, Completed, or Exhausted), NEXT STEP, RECENT ATTEMPTS, and SOCIAL. Keep the notes concise. " +
                            "Treat a lead as one concrete opportunity, separate from the broad purpose. Mark it Completed when it succeeds, especially when you receive the promised reward or finish the task. Mark it Exhausted when the person or place has no further useful opportunity, repeats the same response, or offers only a reward or action you already received. Do not reopen a completed or exhausted lead just because its dialogue option remains available. " +
                            "After a lead is completed or exhausted, immediately replace it with a different opportunity that advances the same purpose. If you have no known lead, step back to the broad purpose and explore a different person, place, trade, or source of work; do not keep revisiting the same NPC or repeating the same dialogue choice. Keep the broad purpose unless it is completed, clearly blocked, overtaken by an urgent event, or contradicted by evidence. " +
                            "Treat conversation with another player as an active thread, not a one-off interruption. If a player addresses you and you have not answered their latest message, mark that you owe a reply. Keep the thread active while they respond or ask questions; clear it when they leave, the exchange naturally ends, or they stop responding after one brief follow-up. Track this compactly so you do not keep talking to someone who has gone quiet. " +
                            "Do not invent clues, events, or motivations. Do not take an in-game action. Return only these six concise labeled fields.";
                        string? updatedPlan = await ai.GetResponse(reflectionPrompt);
                        if (!string.IsNullOrWhiteSpace(updatedPlan))
                        {
                            agentPlan = updatedPlan.Trim();
                            Console.WriteLine("Agent plan updated:\n" + agentPlan);
                        }
                        else
                        {
                            Console.WriteLine("Keeping the previous agent plan because Gemini did not return one.");
                        }
                        shouldReflect = false;
                    }

                    if (awaitingInput)
                    {
                        //var delayMs = Random.Shared.Next(500, 2000);
                        await Task.Delay(delayMs);



                        string send = context + "\n\nCURRENT PLAN:\n" + agentPlan +
                            "Stay in character as the named character in the story. Speak in first person, using natural, concise language that fits this grim fantasy setting. Never suggest relogging, reconnecting, restarting, or troubleshooting the app; answer as the character within the story instead. Do not mention AI, prompts, or being controlled. Reply to what the other person actually said, and do not invent personal history or knowledge. " +
                            "Prefer an action that advances an Open lead. Never repeat a dialogue choice or request that already succeeded, such as asking the same person for a coin after receiving it. If the lead is Completed or Exhausted, choose an action that starts a different lead under the broad purpose; if none is known, explore a different person or place. Do not let a still-visible dialogue option make a finished opportunity seem new. The displayed numbers are current-turn only. " +
                            "The game also supports an unlisted speech command: s [what to say]. Conversation takes priority over pursuing wealth while another player is actively engaging you. If SOCIAL says you owe a reply, answer their latest message directly, then ask at most one natural follow-up question when it fits. If you have just greeted someone and they have not replied yet, use one brief follow-up to invite conversation instead of immediately leaving or switching tasks. If they ask what you are doing, answer in character and mention your current activity naturally. Use the exact form s followed by a space and your message; do not put quotation marks around the spoken words because the game adds them when displaying speech. " +
                            "You can also emote with the unlisted command e [action]. Use it for a brief, visible physical reaction when that fits better than words, such as e smiles and nods to Meomi. The game adds your character's name, so write the action in third person without a subject or quotation marks. Do not invent actions that require objects or contact not established in the scene. " +
                            "Send exactly ONE input per turn: s plus one line of speech; e plus one line of emote text; one current menu number; or free text only when explicitly requested. Never append a menu number or another command after s or e; each command uses the whole turn, and another action can be chosen on the next turn. " +
                            "Do not abandon an active conversation by choosing Back or another menu action. Once the other player has not responded to your follow-up, clear the thread on the next plan update and return to your goal. Avoid repeating greetings or asking the same question twice. " +
                            "First determine what kind of input the game is requesting. If it explicitly asks for free text, such as a character name, provide suitable free text and do not answer with a menu number. For this character's name, choose a fitting fantasy name if none has been established. " +
                            "Otherwise, choose exactly one action from the CURRENT numbered action list and reply with only its exact current number. Do not add an explanation. Remember you are the player.";
                        string response = "1";
                        /*if (error)
                        {
                            error = false;
                            
                        }
                        else
                        {*/
                            string? generatedResponse = await ai.GetResponse(send);
                            if (!string.IsNullOrWhiteSpace(generatedResponse))
                            {
                                response = NormalizeAgentCommand(generatedResponse.Trim());
                            }
                            else
                            {
                                response = IsNamePromptPending() ? "Kaelen" : "1";
                                Console.WriteLine($"Using fallback input '{response}' because Gemini did not return an action.");
                            }
                        //}

                        string framedResponse = "You respond with: " + response + "";

                        AddContext(framedResponse);

                        await SendAsync(response);
                        awaitingInput = false;
                        shouldReflect = true;
                    }
                }
            }
        }

        private bool IsNamePromptPending()
        {
            int namePromptIndex = context.LastIndexOf("What would you like to name", StringComparison.OrdinalIgnoreCase);
            int lastAgentResponseIndex = context.LastIndexOf("You respond with:", StringComparison.OrdinalIgnoreCase);
            return namePromptIndex > lastAgentResponseIndex;
        }

        private static string NormalizeAgentCommand(string response)
        {
            int newlineIndex = response.IndexOfAny(new[] { '\r', '\n' });
            if (newlineIndex >= 0)
                response = response[..newlineIndex].TrimEnd();

            response = response.Trim();
            if (!response.StartsWith("s ", StringComparison.OrdinalIgnoreCase) &&
                !response.StartsWith("e ", StringComparison.OrdinalIgnoreCase))
            {
                return response;
            }

            string command = response[..2];
            string payload = response[2..].Trim();
            if (payload.Length >= 2 &&
                ((payload[0] == '"' && payload[^1] == '"') ||
                 (payload[0] == '\'' && payload[^1] == '\'')))
            {
                payload = payload[1..^1].Trim();
            }

            return command + payload;
        }

    }
}
