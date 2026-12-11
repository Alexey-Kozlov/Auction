using Common.Contracts;
using Common.Contracts.Auction;
using Common.Contracts.ELKSearch;
using MassTransit.Initializers;
using Microsoft.EntityFrameworkCore;
using SearchService.Data;
using SearchService.DTO;

namespace SearchService.Services;

public class SearchServiceSql
{
    private readonly SearchDbContext _context;
    private readonly GrpcElkClient _grpcElkClient;
    private readonly GrpcCommunicationService _grpcCommunicationService;
    private readonly TagSearchService _tagSearchService;

    public SearchServiceSql(SearchDbContext context, GrpcElkClient grpcElkClient, GrpcCommunicationService grpcCommunicationService,
        TagSearchService tagSearchService)
    {
        _context = context;
        _grpcElkClient = grpcElkClient;
        _grpcCommunicationService = grpcCommunicationService;
        _tagSearchService = tagSearchService;
    }

    //SQL поиск по частичному точному совпадению в полях title, properties
    //также производим сортировку и фильтрацию по категориям
    public async Task<ApiResponse<PagedResult<List<AuctionItem>>>> SqlSearchItems(SearchParamsDTO searchParams)
    {
        var query = _context.AuctionItems.AsQueryable();
        query = query.Where(p => p.Commited);
        //используем HashSet для накопления ID аукционов - не будет дубликатов ID
        var auctionIDs = new HashSet<Guid>();
        if (!string.IsNullOrEmpty(searchParams.SearchTerm))
        {
            //поиск по содержимому аукционов
            if (searchParams.AdvSearchParam.Any(p => p == "Auction"))
            {
                //сохраняем найденные в аукционах ID аукционов
                foreach (var item in await _context.AuctionItems.Where(p =>
                    p.Title.ToLower().Contains(searchParams.SearchTerm.ToLower()) ||
                    p.Properties.ToLower().Contains(searchParams.SearchTerm.ToLower()) ||
                    p.Description.ToLower().Contains(searchParams.SearchTerm.ToLower()))
                    .Select(p => p.ItemId).ToListAsync())
                {
                    auctionIDs.Add(item);
                }
            }
            //поиск в комментах
            if (searchParams.AdvSearchParam.Any(p => p == "Comment"))
            {
                //сохраняем найденные в комментах ID аукционов
                foreach (var item in await _grpcCommunicationService.GetCommunicationAuctionItems(searchParams))
                {
                    auctionIDs.Add(item);
                }
            }
            //поиск в тегах
            if (searchParams.AdvSearchParam.Any(p => p == "Tag"))
            {
                //сохраняем найденные в тегах ID аукционов
                foreach (var item in await _tagSearchService.GetTagAuctionIds(searchParams))
                {
                    auctionIDs.Add(item);
                }
            }
        }
        //если бесть результат поиска - отбираем по найденным ID аукционов
        if (!string.IsNullOrEmpty(searchParams.SearchTerm))
        {
            query = query.Where(p => auctionIDs.Contains(p.ItemId));
        }

        //сортировка в зависимости от текстового параметра OrderBy
        query = searchParams.OrderBy switch
        {
            "titleAsc" => query.OrderBy(p => p.Title).ThenBy(p => p.ItemId),
            "titleDesc" => query.OrderByDescending(p => p.Title).ThenByDescending(p => p.ItemId),
            "newAsc" => query.OrderBy(p => p.CreateAt).ThenBy(p => p.ItemId),
            "newDesc" => query.OrderByDescending(p => p.CreateAt).ThenByDescending(p => p.ItemId),
            "endAsc" => query.OrderBy(p => p.AuctionEnd).ThenBy(p => p.ItemId),
            _ => query.OrderByDescending(p => p.AuctionEnd).ThenByDescending(p => p.ItemId)
        };
        //отбор в зависимости от текстового параметра FilterBy
        if (!string.IsNullOrEmpty(searchParams.FilterBy))
        {
            query = searchParams.FilterBy switch
            {
                "finished" => query.Where(p => p.Finished),
                "endingSoon" => query.Where(p => p.AuctionEnd < DateTime.UtcNow.AddHours(24) && !p.Finished),
                _ => query.Where(p => !p.Finished)
            };
        }

        //если ищем свои аукционы
        if (!string.IsNullOrEmpty(searchParams.Seller))
        {
            query = query.Where(p => p.Seller == searchParams.Seller);
        }

        //если ищем выигранные аукционы
        if (!string.IsNullOrEmpty(searchParams.Winner))
        {
            query = query.Where(p => p.Winner == searchParams.Winner);
        }
        var itemsCount = await query.CountAsync();
        var pageCount = 0;
        if (itemsCount > 0)
        {
            pageCount = (itemsCount + searchParams.PageSize - 1) / searchParams.PageSize;
        }
        if (searchParams.PageNumber > pageCount)
        {
            searchParams.PageNumber = pageCount == 0 ? 1 : pageCount;
        }
        var result = await query.Skip((searchParams.PageNumber - 1) * searchParams.PageSize)
        .Take(searchParams.PageSize)
        .ToListAsync();


        return new ApiResponse<PagedResult<List<AuctionItem>>>
        {
            StatusCode = System.Net.HttpStatusCode.OK,
            IsSuccess = true,
            Result = new PagedResult<List<AuctionItem>>()
            {
                Results = result,
                PageCount = pageCount,
                TotalCount = itemsCount
            }
        };
    }

    public async Task<ApiResponse<PagedResult<List<AuctionItem>>>> ElkSearchItems(SearchParamsDTO searchParams)
    {
        //ищем в ELKе и возвращаем ответ
        return await _grpcElkClient.GetElkSearchItems(new ElkSearchRequest(Guid.NewGuid(),
            searchParams.SearchAdv, searchParams.PageNumber, searchParams.PageSize,
            searchParams.UserLogin, searchParams.OrderBy, searchParams.AdvSearchParam));
    }

    public async Task<ApiResponse<AuctionItem>> SearchItemById(Guid id)
    {
        var item = await _context.AuctionItems.Where(p => p.ItemId == id && p.Commited).FirstOrDefaultAsync();
        return new ApiResponse<AuctionItem>
        {
            IsSuccess = true,
            StatusCode = System.Net.HttpStatusCode.OK,
            Result = item
        };
    }
}
