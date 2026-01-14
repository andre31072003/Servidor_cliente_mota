using Grpc.Net.Client;
using GrpcServiceExample;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class Client
{
    private static IConnection connection;
    private static IModel channel;

    static async Task Main(string[] args)
    {
        var cancellationTokenSource = new CancellationTokenSource();
        var grpcChannel = GrpcChannel.ForAddress("https://localhost:7031");
        var client = new TaskService.TaskServiceClient(grpcChannel);

        var (username, password) = GetUserCredentials();
        if (username == null || password == null) return;

        var authResponse = await client.AuthenticateUserAsync(new UserCredentials { Username = username, Password = password });
        Console.WriteLine(authResponse.Message);

        if (authResponse.Success)
        {
            // Iniciar consumidor RabbitMQ em uma task separada após autenticação bem-sucedida
            var consumerTask = System.Threading.Tasks.Task.Run(() => StartRabbitMQConsumer(username, cancellationTokenSource.Token), cancellationTokenSource.Token);

            await DisplayMenu(client, username);

            // Cancelar o consumidor RabbitMQ após sair do menu
            cancellationTokenSource.Cancel();
            await consumerTask;

            // Fechar a conexão RabbitMQ
            connection?.Close();
        }
        else
        {
            Console.WriteLine("Autenticação falhou. Nome de utilizador ou palavra-passe incorretos.");
        }

        Console.WriteLine("Pressione qualquer tecla para sair...");
        Console.ReadKey();
    }

    static (string username, string password) GetUserCredentials()
    {
        Console.Write("Introduza o nome do utilizador: ");
        string username = Console.ReadLine();

        Console.Write("Introduza a palavra-passe: ");
        string password = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            Console.WriteLine("Erro: Nome do utilizador e palavra-passe são obrigatórios.");
            return (null, null);
        }

        return (username, password);
    }

    static async Task DisplayMenu(TaskService.TaskServiceClient client, string username)
    {
        while (true)
        {
            Console.WriteLine("Menu:");
            Console.WriteLine("1. Alocar Tarefa");
            Console.WriteLine("2. Concluir Tarefa");
            Console.WriteLine("3. Associar Serviço");
            Console.WriteLine("4. Desassociar Serviço");
            Console.WriteLine("5. Sair");
            Console.Write("Escolha uma opção: ");
            var option = Console.ReadLine();

            switch (option)
            {
                case "1":
                    await AllocateTask(client, username);
                    break;
                case "2":
                    await CompleteTask(client, username);
                    break;
                case "3":
                    await AssociateService(client, username);
                    break;
                case "4":
                    await DisassociateService(client, username);
                    break;
                case "5":
                    return;
                default:
                    Console.WriteLine("Opção inválida. Tente novamente.");
                    break;
            }
        }
    }

    static async Task AllocateTask(TaskService.TaskServiceClient client, string username)
    {
        var tasksResponse = await client.GetTasksAsync(new UsernameRequest { Username = username });
        Console.WriteLine("Tarefas disponíveis:");
        foreach (var task in tasksResponse.TaskList)
        {
            Console.WriteLine($"Tarefa ID: {task.TarefaId}, Descrição: {task.Descricao}");
        }

        Console.Write("Escolha o ID da tarefa para alocar: ");
        var taskId = Console.ReadLine();
        if (!string.IsNullOrEmpty(taskId))
        {
            var response = await client.AllocateTaskAsync(new TaskRequest { Username = username, TaskId = taskId });
            Console.WriteLine(response.Message);
        }
        else
        {
            Console.WriteLine("ID da tarefa inválido.");
        }
    }

    static async Task CompleteTask(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Introduza o ID da tarefa para concluir: ");
        var taskId = Console.ReadLine();
        if (!string.IsNullOrEmpty(taskId))
        {
            var response = await client.CompleteTaskAsync(new TaskRequest { Username = username, TaskId = taskId });
            Console.WriteLine(response.Message);
        }
        else
        {
            Console.WriteLine("ID da tarefa inválido.");
        }
    }

    static async Task AssociateService(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Introduza o ID do serviço para associar: ");
        var serviceId = Console.ReadLine();
        if (!string.IsNullOrEmpty(serviceId))
        {
            var response = await client.AssociateServiceAsync(new ServiceRequest { Username = username, ServiceId = serviceId });
            Console.WriteLine(response.Message);
        }
        else
        {
            Console.WriteLine("ID do serviço inválido.");
        }
    }

    static async Task DisassociateService(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Tem a certeza que quer desassociar do seu serviço? [S] ou [N]: ");
        var confirmation = Console.ReadLine();
        if (confirmation.ToUpper() == "S")
        {
            var response = await client.DisassociateServiceAsync(new UsernameRequest { Username = username });
            Console.WriteLine(response.Message);
        }
    }

    static void StartRabbitMQConsumer(string username, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory()
        {
            HostName = "localhost",
            Port = 5672,
            UserName = "guest",
            Password = "guest"
        };

        connection = factory.CreateConnection();
        channel = connection.CreateModel();

        // Declare and bind the queue
        string queueName = $"task_notifications_queue_{username}";
        channel.QueueDeclare(queue: queueName,
                             durable: false,
                             exclusive: false,
                             autoDelete: false,
                             arguments: null);

        channel.QueueBind(queue: queueName,
                          exchange: "task_notifications",
                          routingKey: "");

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += (model, ea) =>
        {
            var body = ea.Body.ToArray();
            var message = Encoding.UTF8.GetString(body);
            // Check for the correct notification format
            if (message.StartsWith("Nova tarefa"))
            {
                Console.WriteLine(" [x] Recebida notificação: {0}", message);
            }
        };

        channel.BasicConsume(queue: queueName,
                             autoAck: true,
                             consumer: consumer);

        while (!cancellationToken.IsCancellationRequested)
        {
            Thread.Sleep(100); // Add a small delay to not occupy the CPU
        }
    }
}
