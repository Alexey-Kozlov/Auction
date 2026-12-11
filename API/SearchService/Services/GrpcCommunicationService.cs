using Common.Contracts;
using Common.Contracts.Auction;
using Common.Contracts.Communication;
using Common.Contracts.Report;
using SearchService.Data;
using SearchService.DTO;

namespace SearchService.Services;

public class GrpcCommunicationService
{
    private readonly SearchDbContext _dbContext;
    private readonly GrpcCommunicationClient _grpcCommunicationClient;

    public GrpcCommunicationService(SearchDbContext dbContext, GrpcCommunicationClient grpcCommunicationClient)
    {
        _dbContext = dbContext;
        _grpcCommunicationClient = grpcCommunicationClient;
    }

    //поиск аукционов по сообщениям пользователей
    public async Task<List<Guid>> GetCommunicationAuctionItems(SearchParamsDTO searchParams)
    {
        // делаем запрос к микросервису комментариев для получения списка ID аукционов,
        // содержащих часть указанной поисковой фразы
        var query = new SqlQuery();
        query.Text = "select * from \"CommunicationItems\" where \"Message\" ilike {0}";
        query.Parameters.Add("%" + searchParams.SearchTerm + "%");
        query.Text += " limit 3000";
        //получили список ID аукционов, где встречается в сообщениях указанная поисковая фраза
        return _grpcCommunicationClient.GetCommunicationAuctionItems(query).GetAwaiter().GetResult();

    }
}
