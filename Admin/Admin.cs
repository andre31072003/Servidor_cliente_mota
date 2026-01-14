using Grpc.Net.Client;
using GrpcServiceExample;
using System;
using System.Threading.Tasks;

class Admin
{
    static async Task Main(string[] args)
    {
        var channel = GrpcChannel.ForAddress("https://localhost:7031");
        var taskService = new TaskService.TaskServiceClient(channel);

        var (username, password) = GetAdminCredentials();
        if (username == null || password == null) return;

        var authResponse = await taskService.AuthenticateAdminAsync(new AdminCredentials { Username = username, Password = password });
        Console.WriteLine(authResponse.Message);

        if (authResponse.Success)
        {
            await DisplayAdminMenu(taskService, username);
        }
        else
        {
            Console.WriteLine("Autenticação falhou. Nome de utilizador ou palavra-passe incorretos.");
        }

        Console.WriteLine("Pressione qualquer tecla para sair...");
        Console.ReadKey();
    }

    static (string username, string password) GetAdminCredentials()
    {
        Console.Write("Introduza o nome do administrador: ");
        string username = Console.ReadLine();

        Console.Write("Introduza a palavra-passe: ");
        string password = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            Console.WriteLine("Erro: Nome do administrador e palavra-passe são obrigatórios.");
            return (null, null);
        }

        return (username, password);
    }

    static async Task DisplayAdminMenu(TaskService.TaskServiceClient client, string username)
    {
        while (true)
        {
            Console.WriteLine("Menu:");
            Console.WriteLine("1. Listar Informação do Serviço");
            Console.WriteLine("2. Introduzir Nova Tarefa");
            Console.WriteLine("3. Atualizar Informação da Tarefa");
            Console.WriteLine("4. Adicionar Moto a um Serviço");
            Console.WriteLine("5. Remover Tarefa");
            Console.WriteLine("6. Sair");
            Console.Write("Escolha uma opção: ");
            var option = Console.ReadLine();

            switch (option)
            {
                case "1":
                    await ListServiceInfo(client, username);
                    break;
                case "2":
                    await AddNewTask(client, username);
                    break;
                case "3":
                    await UpdateTaskInfo(client, username);
                    break;
                case "4":
                    await AddMotoToService(client);
                    break;
                case "5":
                    await RemoveTask(client, username);
                    break;
                case "6":
                    return;
                default:
                    Console.WriteLine("Opção inválida. Tente novamente.");
                    break;
            }
        }
    }
    static async Task ListServiceInfo(TaskService.TaskServiceClient client, string username)
    {
        var response = await client.ListServiceInfoAsync(new UsernameRequest { Username = username });
        Console.WriteLine(string.Join(Environment.NewLine, response.Tasks));
    }

    static async Task AddNewTask(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Introduza a descrição da nova tarefa: ");
        var description = Console.ReadLine();
        var response = await client.AddNewTaskAsync(new TaskDescription { Username = username, Description = description });
        Console.WriteLine(response.Message);
    }

    static async Task RemoveTask(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Introduza o ID da tarefa a remover: ");
        var taskId = Console.ReadLine();
        if (!string.IsNullOrEmpty(taskId))
        {
            var response = await client.RemoveTaskAsync(new TaskRequest { Username = username, TaskId = taskId });
            Console.WriteLine(response.Message);
        }
        else
        {
            Console.WriteLine("ID da tarefa inválido.");
        }
    }


    static async Task UpdateTaskInfo(TaskService.TaskServiceClient client, string username)
    {
        Console.Write("Introduza o ID da tarefa a atualizar: ");
        var taskId = Console.ReadLine();
        Console.Write("Introduza a nova descrição da tarefa: ");
        var newDescription = Console.ReadLine();
        var response = await client.UpdateTaskInfoAsync(new TaskUpdateRequest { Username = username, TaskId = taskId, NewDescription = newDescription });
        Console.WriteLine(response.Message);
    }

    static async Task AddMotoToService(TaskService.TaskServiceClient client)
    {
        Console.Write("Introduza o ID do cliente: ");
        var serviceId = Console.ReadLine();
        Console.Write("Introduza o ID da moto: ");
        var motoId = Console.ReadLine();
        var response = await client.AddMotoToServiceAsync(new MotoRequest { ServiceId = serviceId, MotoId = motoId });
        Console.WriteLine(response.Message);
    }
}
