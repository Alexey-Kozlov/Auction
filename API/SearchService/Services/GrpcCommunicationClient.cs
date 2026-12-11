using System.Text.Json;
using Common.Contracts;
using Common.Contracts.Communication;
using Common.Contracts.Report;
using CommunicationService;
using Grpc.Core;
using Grpc.Net.Client;

namespace SearchService.Services;

public class GrpcCommunicationClient
{
    private readonly IConfiguration _config;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private Metadata headers = new();
    public GrpcCommunicationClient(IConfiguration config, IHttpContextAccessor httpContextAccessor)
    {
        _config = config;
        _httpContextAccessor = httpContextAccessor;
        //добавляем авторизацию в GRPC-запрос из полученного http-контекста, иначе будет 401 ответ
        headers.Add("Authorization", $"{_httpContextAccessor.HttpContext.Request.Headers["Authorization"]}");
    }

    public async Task<List<Guid>> GetCommunicationAuctionItems(SqlQuery query)
    {
        var channel = GrpcChannel.ForAddress(_config["GrpcCommunicationSearch"], new GrpcChannelOptions
        {
            MaxSendMessageSize = int.MaxValue,
            MaxReceiveMessageSize = int.MaxValue
        });
        var client = new GrpcReports.GrpcReportsClient(channel);
        var request = new GetCommunicationReportRequest { CommunicationReportRequest = JsonSerializer.Serialize(query) };
        try
        {
            var reply = await client.GetCommunicationReportAsync(request, headers);
            var result = JsonSerializer.Deserialize<ApiResponse<List<CommunicationItem>>>(reply.CommunicationRezult);
            return result.Result.Select(p => p.AuctionId.Value).ToList();
        }
        catch (RpcException ex)
        {
            Console.WriteLine($"{DateTime.Now} Ошибка GRPC - {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{DateTime.Now} Невозможно вызвать GrpcCommunicationSearch сервер - {ex.Message}");
            return null;
        }
    }
}

