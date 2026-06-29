using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace PersonCrud.Api.Services;

public class RabbitMqPublisher : IRabbitMqPublisher, IDisposable
{
    private readonly IConfiguration _config;
    private readonly ILogger<RabbitMqPublisher> _logger;
    private IConnection? _connection;
    private IModel? _channel;
    private readonly object _lock = new();

    public RabbitMqPublisher(IConfiguration config, ILogger<RabbitMqPublisher> logger)
    {
        _config = config;
        _logger = logger;
    }

    private void EnsureConnection()
    {
        if (_connection != null && _connection.IsOpen && _channel != null && _channel.IsOpen)
        {
            return;
        }

        lock (_lock)
        {
            if (_connection != null && _connection.IsOpen && _channel != null && _channel.IsOpen)
            {
                return;
            }

            _channel?.Dispose();
            _connection?.Dispose();

            var host = _config["RabbitMQ:HostName"] ?? "localhost";
            var portStr = _config["RabbitMQ:Port"];
            var user = _config["RabbitMQ:UserName"] ?? "guest";
            var pass = _config["RabbitMQ:Password"] ?? "guest";

            int port = 5672;
            if (!string.IsNullOrEmpty(portStr))
            {
                int.TryParse(portStr, out port);
            }

            _logger.LogInformation("Connecting to RabbitMQ at {Host}:{Port} as {User}...", host, port, user);

            var factory = new ConnectionFactory
            {
                HostName = host,
                Port = port,
                UserName = user,
                Password = pass
            };

            int retries = 5;
            while (retries > 0)
            {
                try
                {
                    _connection = factory.CreateConnection();
                    _channel = _connection.CreateModel();

                    _channel.ExchangeDeclare(exchange: "person.exchange", type: ExchangeType.Direct, durable: true);
                    _channel.QueueDeclare(queue: "person.events", durable: true, exclusive: false, autoDelete: false);
                    _channel.QueueBind(queue: "person.events", exchange: "person.exchange", routingKey: "person.event");

                    _logger.LogInformation("Successfully connected to RabbitMQ and declared exchange/queue.");
                    return;
                }
                catch (Exception ex)
                {
                    retries--;
                    if (retries == 0)
                    {
                        _logger.LogError(ex, "Failed to connect to RabbitMQ after multiple retries.");
                        throw;
                    }
                    _logger.LogWarning("RabbitMQ connection failed. Retrying in 3 seconds... ({Message})", ex.Message);
                    Thread.Sleep(3000);
                }
            }
        }
    }

    public void PublishPersonEvent(string action, object personData)
    {
        try
        {
            EnsureConnection();

            if (_channel == null)
            {
                throw new InvalidOperationException("RabbitMQ channel is not initialized.");
            }

            var eventMessage = new
            {
                Action = action,
                Timestamp = DateTime.UtcNow,
                Data = personData
            };

            var messageJson = JsonSerializer.Serialize(eventMessage);
            var body = Encoding.UTF8.GetBytes(messageJson);

            var properties = _channel.CreateBasicProperties();
            properties.Persistent = true;

            _channel.BasicPublish(
                exchange: "person.exchange",
                routingKey: "person.event",
                basicProperties: properties,
                body: body);

            _logger.LogInformation("Published person event ({Action}) to RabbitMQ: {Message}", action, messageJson);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish person event to RabbitMQ.");
        }
    }

    public void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
    }
}
