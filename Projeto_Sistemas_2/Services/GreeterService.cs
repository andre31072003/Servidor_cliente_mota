using GrpcServiceExample;
using Grpc.Core;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CsvHelper;
using CsvHelper.Configuration;
using System.Threading.Tasks;
using RabbitMQ.Client;
using System.Text;

namespace Projeto_Sistemas_2.Services
{
    public class TaskServiceImpl : TaskService.TaskServiceBase
    {
        private const string UserCredentialsFile = @"C:\Users\Utilizador\Desktop\UNIVERSIDADE\3ºano\Sistemas\ficheiros pt2\Alocacao_Cliente_Servico.csv";
        private const string AdminCredentialsFile = @"C:\Users\Utilizador\Desktop\UNIVERSIDADE\3ºano\Sistemas\ficheiros pt2\Alocacao_Admin_Servico.csv";
        private const string TaskFilesDirectory = @"C:\Users\Utilizador\Desktop\UNIVERSIDADE\3ºano\Sistemas\ficheiros pt2\";
        private static readonly object _lock = new object();

        // Dicionário de mapeamento de prefixos
        private readonly Dictionary<string, string> servicePrefixMap = new Dictionary<string, string>
        {
            { "Servico_A", "SA_T" },
            { "Servico_B", "SB_T" },
            { "Servico_C", "SC_T" },
            { "Servico_D", "SD_T" },
        };

        public override global::System.Threading.Tasks.Task<AuthReply> AuthenticateUser(UserCredentials request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação de autenticação para o usuário: {request.Username}");
            bool isAuthenticated = Authenticate(request.Username, request.Password, UserCredentialsFile);
            string message;

            if (isAuthenticated)
            {
                var serviceId = FindServiceForClient(request.Username);
                if (serviceId != null)
                {
                    var tasks = GetAssignedTasks(request.Username, serviceId);
                    message = $"Autenticação bem-sucedida. Cliente {request.Username} está alocado para o serviço: {serviceId}\nTarefas:\n{tasks}";
                }
                else
                {
                    message = "Autenticação bem-sucedida, mas cliente não está alocado para nenhum serviço.";
                }
            }
            else
            {
                message = "Autenticação falhou.";
            }

            return global::System.Threading.Tasks.Task.FromResult(new AuthReply
            {
                Success = isAuthenticated,
                Message = message
            });
        }

        public override global::System.Threading.Tasks.Task<AuthReply> AuthenticateAdmin(AdminCredentials request, ServerCallContext context)
        {
            bool isAuthenticated = AuthenticateAdmin(request.Username, request.Password);
            string message = isAuthenticated ? "Autenticação bem-sucedida" : "Autenticação falhou";
            return global::System.Threading.Tasks.Task.FromResult(new AuthReply
            {
                Success = isAuthenticated,
                Message = message
            });
        }

        public override global::System.Threading.Tasks.Task<TasksReply> GetTasks(UsernameRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação de tarefas para o usuário: {request.Username}");
            string serviceId = FindServiceForClient(request.Username);
            var tasks = GetAvailableTasksWithIds(serviceId);
            var taskReplies = tasks.Select(t => new TaskInfo { TarefaId = t.TarefaId, Descricao = t.Descricao }).ToList();
            return global::System.Threading.Tasks.Task.FromResult(new TasksReply { TaskList = { taskReplies } });
        }

        private List<Task> GetAvailableTasksWithIds(string serviceId)
        {
            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            using (var reader = new StreamReader(serviceCsvFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                return csv.GetRecords<Task>().Where(task => task.Estado == "Nao alocado").ToList();
            }
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> AllocateTask(TaskRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para alocar tarefa {request.TaskId} ao usuário: {request.Username}");

            string serviceId = FindServiceForClient(request.Username);
            if (HasTaskInProgress(request.Username, serviceId))
            {
                return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = "Erro: O cliente já tem uma tarefa 'Em curso'. Conclua a tarefa atual antes de alocar uma nova." });
            }

            string response = UpdateTaskStatusAndAssignClient(request.TaskId, "Em curso", request.Username);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> CompleteTask(TaskRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para completar tarefa {request.TaskId} ao usuário: {request.Username}");
            string response = CompleteTask(request.TaskId, request.Username);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> DisassociateService(UsernameRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para disassociar o usuário: {request.Username} do serviço");
            string response = DisassociateService(request.Username);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> AssociateService(ServiceRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para associar o usuário: {request.Username} ao serviço {request.ServiceId}");
            string response = AssociateService(request.Username, request.ServiceId);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<ServiceInfoReply> ListServiceInfo(UsernameRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para listar informações do serviço para o usuário: {request.Username}");
            string info = ListServiceInfo(request.Username);
            return global::System.Threading.Tasks.Task.FromResult(new ServiceInfoReply { Tasks = { info.Split('\n') } });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> AddNewTask(TaskDescription request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para adicionar nova tarefa pelo admin: {request.Username}");
            string response = AddNewTask(request.Username, request.Description);

            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }
        public override global::System.Threading.Tasks.Task<TaskResponse> RemoveTask(TaskRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para remover tarefa {request.TaskId} pelo admin: {request.Username}");
            string response = RemoveTask(request.Username, request.TaskId);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> UpdateTaskInfo(TaskUpdateRequest request, ServerCallContext context)
        {
            Console.WriteLine($"Recebida solicitação para atualizar tarefa {request.TaskId} pelo admin: {request.Username}");
            string response = UpdateTaskInfo(request.Username, request.TaskId, request.NewDescription);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        public override global::System.Threading.Tasks.Task<TaskResponse> AddMotoToService(MotoRequest request, ServerCallContext context)
        {
            string response = AddMotoToService(request.ServiceId, request.MotoId);
            return global::System.Threading.Tasks.Task.FromResult(new TaskResponse { Message = response });
        }

        private bool Authenticate(string username, string password, string credentialsFile)
        {
            try
            {
                using (var reader = new StreamReader(credentialsFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    var records = csv.GetRecords<User>();
                    return records.Any(user => user.ClienteId == username && user.Password == password);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erro ao ler o ficheiro CSV: {ex.Message}");
                return false;
            }
        }

        private bool AuthenticateAdmin(string username, string password)
        {
            try
            {
                using (var reader = new StreamReader(AdminCredentialsFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    var records = csv.GetRecords<Admin>();
                    return records.Any(admin => admin.AdminId == username && admin.Password == password);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erro ao ler o ficheiro CSV: {ex.Message}");
                return false;
            }
        }

        private string FindServiceForClient(string clientId)
        {
            using (var reader = new StreamReader(UserCredentialsFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                csv.Context.RegisterClassMap<ServiceMap>();
                var records = csv.GetRecords<Service>();
                return records.FirstOrDefault(service => service.ClienteId == clientId)?.ServicoId;
            }
        }

        private string FindServiceForAdmin(string adminId)
        {
            using (var reader = new StreamReader(AdminCredentialsFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                var records = csv.GetRecords<Admin>();
                return records.FirstOrDefault(admin => admin.AdminId == adminId)?.ServicoId;
            }
        }

        private List<string> GetAvailableTasks(string serviceId)
        {
            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            using (var reader = new StreamReader(serviceCsvFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                return csv.GetRecords<Task>().Where(task => task.Estado == "Nao alocado").Select(task => task.Descricao).ToList();
            }
        }

        private string AddNewTask(string username, string description)
        {
            string serviceId = FindServiceForAdmin(username);
            if (serviceId == null)
            {
                return "Erro: Administrador não associado a nenhum serviço.";
            }

            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            List<Task> tasks;
            if (File.Exists(serviceCsvFile))
            {
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    tasks = csv.GetRecords<Task>().ToList();
                }
            }
            else
            {
                tasks = new List<Task>();
            }

            // Gerar o ID da tarefa com o prefixo apropriado
            string taskPrefix = servicePrefixMap.ContainsKey(serviceId) ? servicePrefixMap[serviceId] : "T";
            string newTaskId = $"{taskPrefix}{tasks.Count + 1}";

            var newTask = new Task
            {
                TarefaId = newTaskId,
                Descricao = description,
                Estado = "Nao alocado",
            };
            tasks.Add(newTask);

            using (var writer = new StreamWriter(serviceCsvFile))
            using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
            {
                csv.WriteRecords(tasks);
            }

            // Chamar a função de notificação assíncrona
            System.Threading.Tasks.Task.Run(() => NotifyClientsOfNewTask(serviceId, newTaskId));

            return $"Nova tarefa adicionada ao serviço {serviceId}.";
        }

        private string RemoveTask(string username, string taskId)
        {
            string serviceId = FindServiceForAdmin(username);
            if (serviceId == null)
            {
                return "Erro: Administrador não associado a nenhum serviço.";
            }

            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            List<Task> tasks;
            if (File.Exists(serviceCsvFile))
            {
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    tasks = csv.GetRecords<Task>().ToList();
                }

                var taskToRemove = tasks.FirstOrDefault(task => task.TarefaId == taskId);
                if (taskToRemove != null)
                {
                    if (!string.IsNullOrEmpty(taskToRemove.ClienteId))
                    {
                        return $"Erro: Tarefa {taskId} está associada a um cliente e não pode ser removida.";
                    }

                    tasks.Remove(taskToRemove);

                    using (var writer = new StreamWriter(serviceCsvFile))
                    using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                    {
                        csv.WriteRecords(tasks);
                    }

                    return $"Tarefa {taskId} removida com sucesso.";
                }
                else
                {
                    return $"Tarefa com ID {taskId} não encontrada.";
                }
            }
            else
            {
                return $"Arquivo CSV de tarefas não encontrado: {serviceCsvFile}.";
            }
        }

        // Função para adicionar uma moto a um serviço
        public string AddMotoToService(string clientId, string motoId)
        {
            string serviceCsvFile = UserCredentialsFile;
            List<User> users;

            if (File.Exists(serviceCsvFile))
            {
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    csv.Context.RegisterClassMap<UserMap>();
                    users = csv.GetRecords<User>().ToList();
                }

                var userToUpdate = users.FirstOrDefault(u => u.ClienteId == clientId);
                if (userToUpdate != null)
                {
                    userToUpdate.MotaId = motoId;

                    using (var writer = new StreamWriter(serviceCsvFile))
                    using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                    {
                        csv.Context.RegisterClassMap<UserMap>();
                        csv.WriteRecords(users);
                    }

                    return $"Moto {motoId} adicionada ao cliente {clientId}.";
                }
                else
                {
                    return $"Erro: Cliente com ID {clientId} não encontrado.";
                }
            }
            else
            {
                return $"Erro: Arquivo CSV não encontrado.";
            }
        }

        private string UpdateTaskInfo(string username, string taskId, string newDescription)
        {
            string serviceId = FindServiceForAdmin(username);
            if (serviceId == null)
            {
                return "Erro: Administrador não associado a nenhum serviço.";
            }

            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            List<Task> tasks;
            using (var reader = new StreamReader(serviceCsvFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                tasks = csv.GetRecords<Task>().ToList();
            }

            var taskToUpdate = tasks.FirstOrDefault(task => task.TarefaId == taskId);
            if (taskToUpdate != null)
            {
                taskToUpdate.Descricao = newDescription;

                using (var writer = new StreamWriter(serviceCsvFile))
                using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                {
                    csv.WriteRecords(tasks);
                }

                return $"Tarefa {taskId} atualizada com nova descrição.";
            }
            else
            {
                return $"Tarefa com ID {taskId} não encontrada.";
            }
        }

        private string CompleteTask(string taskId, string clientId)
        {
            lock (_lock)
            {
                string serviceId = FindServiceForClient(clientId);
                if (serviceId == null)
                {
                    return "Erro ao encontrar o serviço associado ao cliente.";
                }

                string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
                List<Task> tasks;
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    tasks = csv.GetRecords<Task>().ToList();
                }

                var taskToComplete = tasks.FirstOrDefault(task => task.TarefaId == taskId);
                if (taskToComplete != null)
                {
                    if (taskToComplete.Estado == "Concluido")
                    {
                        return "Essa tarefa já está concluída. Escolha outra!";
                    }
                    else if (taskToComplete.Estado == "Em curso")
                    {
                        taskToComplete.Estado = "Concluido";

                        using (var writer = new StreamWriter(serviceCsvFile))
                        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                        {
                            csv.WriteRecords(tasks);
                        }

                        return $"Tarefa {taskId} atualizada para 'Concluido'.";
                    }
                    else
                    {
                        return $"Tarefa {taskId} não está 'Em curso'.";
                    }
                }
                else
                {
                    return $"Tarefa com ID {taskId} não encontrada.";
                }
            }
        }

        private string DisassociateService(string clientId)
        {
            lock (_lock)
            {
                string serviceId = FindServiceForClient(clientId);
                if (serviceId == null)
                {
                    return $"Erro: cliente {clientId} não está associado a nenhum serviço.";
                }

                // Verifica se o cliente tem tarefas 'Em curso'
                string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
                if (File.Exists(serviceCsvFile))
                {
                    using (var reader = new StreamReader(serviceCsvFile))
                    using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                    {
                        var tasksInProgress = csv.GetRecords<Task>().Any(t => t.ClienteId == clientId && t.Estado == "Em curso");
                        if (tasksInProgress)
                        {
                            return "Erro: não é possível desassociar do serviço enquanto houver tarefas 'Em curso'.";
                        }
                    }
                }

                string servicos_pasta = $@"{UserCredentialsFile}";
                // Atualiza o arquivo de associação de clientes e serviços
                if (File.Exists(servicos_pasta))
                {
                    List<Service> services;
                    using (var reader = new StreamReader(servicos_pasta))
                    using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                    {
                        csv.Context.RegisterClassMap<ServiceMap>();
                        services = csv.GetRecords<Service>().ToList();
                    }

                    var serviceToUpdate = services.FirstOrDefault(service => service.ClienteId == clientId);
                    if (serviceToUpdate != null)
                    {
                        serviceToUpdate.ServicoId = "Nao alocado";

                        using (var writer = new StreamWriter(servicos_pasta))
                        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                        {
                            csv.WriteRecords(services);
                        }

                        return $"Cliente {clientId} foi desassociado do serviço.";
                    }
                    else
                    {
                        return $"Cliente com ID {clientId} não encontrado.";
                    }
                }
                else
                {
                    return $"Arquivo CSV de serviços não encontrado: {UserCredentialsFile}.";
                }
            }
        }

        private string AssociateService(string clientId, string serviceId)
        {
            lock (_lock)
            {
                string currentServiceId = FindServiceForClient(clientId);
                if (currentServiceId != "Nao alocado")
                {
                    return $"Erro: cliente {clientId} já está associado a um serviço.";
                }

                string servicos_pasta = $@"{UserCredentialsFile}";
                // Atualiza o arquivo de associação de clientes e serviços
                if (File.Exists(servicos_pasta))
                {
                    List<Service> services;
                    using (var reader = new StreamReader(servicos_pasta))
                    using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                    {
                        csv.Context.RegisterClassMap<ServiceMap>();
                        services = csv.GetRecords<Service>().ToList();
                    }

                    var serviceToUpdate = services.FirstOrDefault(service => service.ClienteId == clientId);
                    if (serviceToUpdate != null)
                    {
                        serviceToUpdate.ServicoId = serviceId;

                        using (var writer = new StreamWriter(servicos_pasta))
                        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                        {
                            csv.WriteRecords(services);
                        }

                        return $"Cliente {clientId} foi associado ao serviço {serviceId}.";
                    }
                    else
                    {
                        return $"Cliente com ID {clientId} não encontrado.";
                    }
                }
                else
                {
                    return $"Arquivo CSV de serviços não encontrado: {UserCredentialsFile}.";
                }
            }
        }

        private string ListServiceInfo(string username)
        {
            string serviceId = FindServiceForAdmin(username);
            if (serviceId == null)
            {
                return "Erro: Administrador não associado a nenhum serviço.";
            }

            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            if (!File.Exists(serviceCsvFile))
            {
                return "Erro: Arquivo de tarefas do serviço não encontrado.";
            }

            var tasks = new List<Task>();
            using (var reader = new StreamReader(serviceCsvFile))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                tasks = csv.GetRecords<Task>().ToList();
            }

            var tasksInfo = tasks.Select(task => $"Tarefa ID: {task.TarefaId}, Descrição: {task.Descricao}, Estado: {task.Estado}, Cliente ID: {task.ClienteId}");
            return string.Join("\n", tasksInfo);
        }

        private void NotifyClientsOfNewTask(string serviceId, string taskId)
        {
            var factory = new ConnectionFactory()
            {
                HostName = "localhost",
                Port = 5672,
                UserName = "guest",
                Password = "guest"
            };

            using var connection = factory.CreateConnection();
            using var channel = connection.CreateModel();

            channel.ExchangeDeclare(exchange: "task_notifications", type: ExchangeType.Fanout);

            string notificationMessage = $"Nova tarefa {taskId} disponível no serviço {serviceId}";
            var body = Encoding.UTF8.GetBytes(notificationMessage);

            channel.BasicPublish(exchange: "task_notifications",
                                 routingKey: "",
                                 basicProperties: null,
                                 body: body);

            Console.WriteLine("Notificação enviada para todos os clientes.");
        }

        private bool HasTaskInProgress(string clientId, string serviceId)
        {
            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            if (File.Exists(serviceCsvFile))
            {
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    var tasks = csv.GetRecords<Task>();
                    return tasks.Any(task => task.ClienteId == clientId && task.Estado == "Em curso");
                }
            }
            return false;
        }

        private string UpdateTaskStatusAndAssignClient(string taskId, string newStatus, string clientId)
        {
            string serviceId = FindServiceForClient(clientId);
            lock (_lock)
            {
                string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
                if (File.Exists(serviceCsvFile))
                {
                    List<Task> tasks;
                    using (var reader = new StreamReader(serviceCsvFile))
                    using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                    {
                        tasks = csv.GetRecords<Task>().ToList();
                    }

                    var taskToUpdate = tasks.FirstOrDefault(task => task.TarefaId == taskId && task.Estado == "Nao alocado");
                    if (taskToUpdate != null)
                    {
                        taskToUpdate.Estado = newStatus;
                        taskToUpdate.ClienteId = clientId;

                        using (var writer = new StreamWriter(serviceCsvFile))
                        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                        {
                            csv.WriteRecords(tasks);
                        }

                        return $"Tarefa {taskId} atualizada para '{newStatus}' e ClienteId '{clientId}' adicionado.";
                    }
                    else
                    {
                        return $"Tarefa com ID {taskId} não encontrada ou não está 'Nao alocado'.";
                    }
                }
                else
                {
                    return $"Arquivo CSV de tarefas não encontrado: {serviceCsvFile}.";
                }
            }
        }

        private string GetAssignedTasks(string clientId, string serviceId)
        {
            string serviceCsvFile = $@"{TaskFilesDirectory}{serviceId}.csv";
            StringBuilder assignedTasksString = new StringBuilder();

            if (File.Exists(serviceCsvFile))
            {
                using (var reader = new StreamReader(serviceCsvFile))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    var tasks = csv.GetRecords<Task>().Where(t => t.ClienteId == clientId).ToList();

                    if (tasks.Any())
                    {
                        assignedTasksString.AppendLine("Tarefas do Cliente: ");

                        foreach (var task in tasks)
                        {
                            assignedTasksString.AppendLine($"Tarefa ID: {task.TarefaId}, Nome: {task.Descricao}, Estado: {task.Estado}");
                        }
                    }
                    else
                    {
                        assignedTasksString.AppendLine("O cliente não está alocado a nenhuma tarefa.");
                    }
                }
            }
            else
            {
                assignedTasksString.AppendLine("Arquivo de tarefas não encontrado para o serviço especificado.");
            }

            return assignedTasksString.ToString();
        }

        // Mapeamento da classe User para CsvHelper
        public sealed class UserMap : ClassMap<User>
        {
            public UserMap()
            {
                Map(m => m.ClienteId).Name("ClienteId");
                Map(m => m.ServicoId).Name("ServicoId");
                Map(m => m.Password).Name("Password");
                Map(m => m.MotaId).Name("MotaId");
            }
        }

        public sealed class ServiceMap : ClassMap<Service>
        {
            public ServiceMap()
            {
                Map(m => m.ClienteId).Name("ClienteId");
                Map(m => m.ServicoId).Name("ServicoId");
                Map(m => m.Password).Name("Password");
            }
        }

        public sealed class AdminMap : ClassMap<Admin>
        {
            public AdminMap()
            {
                Map(m => m.AdminId).Name("AdminId");
                Map(m => m.Password).Name("Password");
                Map(m => m.ServicoId).Name("ServicoId");
            }
        }

        public sealed class TaskMap : ClassMap<Task>
        {
            public TaskMap()
            {
                Map(m => m.TarefaId).Name("TarefaId");
                Map(m => m.Descricao).Name("Descricao");
                Map(m => m.Estado).Name("Estado");
                Map(m => m.ClienteId).Name("ClienteId");
            }
        }

        public class Service
        {
            public string ClienteId { get; set; }
            public string ServicoId { get; set; }
            public string Password { get; set; }
        }

        public class Admin
        {
            public string AdminId { get; set; }
            public string Password { get; set; }
            public string ServicoId { get; set; }
        }

        public class Task
        {
            public string TarefaId { get; set; }
            public string Descricao { get; set; }
            public string Estado { get; set; }
            public string ClienteId { get; set; }
        }

        // Classe User
        public class User
        {
            public string ClienteId { get; set; }
            public string ServicoId { get; set; }
            public string Password { get; set; }
            public string MotaId { get; set; }
        }

        public class Moto
        {
            public string MotoId { get; set; }
        }
    }
}
