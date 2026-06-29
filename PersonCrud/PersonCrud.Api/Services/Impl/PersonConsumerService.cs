using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PersonCrud.Api.Services;

public class PersonConsumerService : BackgroundService
{
    private readonly IConfiguration _config;
    private readonly ILogger<PersonConsumerService> _logger;
    private IConnection? _connection;
    private IModel? _channel;
    private string? _consumerTag;

    public PersonConsumerService(IConfiguration config, ILogger<PersonConsumerService> logger)
    {
        _config = config;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.Register(() =>
        {
            _logger.LogInformation("Stopping RabbitMQ background consumer...");
            if (_channel != null && _channel.IsOpen && !string.IsNullOrEmpty(_consumerTag))
            {
                _channel.BasicCancel(_consumerTag);
            }
            _channel?.Dispose();
            _connection?.Dispose();
        });

        Task.Run(() => StartConsumer(stoppingToken), stoppingToken);

        return Task.CompletedTask;
    }

    private void StartConsumer(CancellationToken stoppingToken)
    {
        var host = _config["RabbitMQ:HostName"] ?? "localhost";
        var portStr = _config["RabbitMQ:Port"];
        var user = _config["RabbitMQ:UserName"] ?? "guest";
        var pass = _config["RabbitMQ:Password"] ?? "guest";

        int port = 5672;
        if (!string.IsNullOrEmpty(portStr))
        {
            int.TryParse(portStr, out port);
        }

        var factory = new ConnectionFactory
        {
            HostName = host,
            Port = port,
            UserName = user,
            Password = pass,
            AutomaticRecoveryEnabled = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("Background Consumer: Connecting to RabbitMQ at {Host}:{Port}...", host, port);
                _connection = factory.CreateConnection();
                _channel = _connection.CreateModel();

                _channel.ExchangeDeclare(exchange: "person.exchange", type: ExchangeType.Direct, durable: true);
                _channel.QueueDeclare(queue: "person.events", durable: true, exclusive: false, autoDelete: false);
                _channel.QueueBind(queue: "person.events", exchange: "person.exchange", routingKey: "person.event");

                var consumer = new EventingBasicConsumer(_channel);
                consumer.Received += (sender, ea) =>
                {
                    try
                    {
                        var body = ea.Body.ToArray();
                        var message = Encoding.UTF8.GetString(body);
                        
                        _logger.LogInformation("RabbitMQ Consumer: Received person event: {Message}", message);

                        _channel.BasicAck(deliveryTag: ea.DeliveryTag, multiple: false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing RabbitMQ consumer message.");
                        _channel.BasicNack(deliveryTag: ea.DeliveryTag, multiple: false, requeue: true);
                    }
                };

                _consumerTag = _channel.BasicConsume(queue: "person.events", autoAck: false, consumer: consumer);
                _logger.LogInformation("RabbitMQ Consumer: Registered successfully. Listening on 'person.events' queue.");
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("RabbitMQ Consumer: Connection failed, retrying in 5 seconds... ({Message})", ex.Message);
                try
                {
                    _channel?.Dispose();
                    _connection?.Dispose();
                }
                catch { /* Ignore close/dispose errors */ }

                if (stoppingToken.WaitHandle.WaitOne(5000))
                {
                    break;
                }
            }
        }
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        base.Dispose();
    }
}
