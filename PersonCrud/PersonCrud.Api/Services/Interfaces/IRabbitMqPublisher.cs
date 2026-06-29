namespace PersonCrud.Api.Services;

public interface IRabbitMqPublisher
{
    void PublishPersonEvent(string action, object personData);
}
