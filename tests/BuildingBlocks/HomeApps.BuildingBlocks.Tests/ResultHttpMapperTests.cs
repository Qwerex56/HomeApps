using FluentResults;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application;
using HomeApps.BuildingBlocks.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace HomeApps.BuildingBlocks.Tests;

public sealed class ResultHttpMapperTests
{
    private static readonly System.Text.Json.JsonSerializerOptions WebJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    [Fact]
    public void Any_error_maps_to_400_with_its_message()
    {
        var httpResult = Result.Fail("Household is full.").ToHttpResult();

        var problem = Assert.IsType<ProblemHttpResult>(httpResult);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("Household is full.", problem.ProblemDetails.Detail);
    }

    [Fact]
    public void Field_errors_map_to_a_validation_problem()
    {
        var httpResult = Result.Fail(ValidationErrors.ForField("Name", "Required.")).ToHttpResult();

        var problem = Assert.IsType<ValidationProblem>(httpResult);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["Required."], problem.ProblemDetails.Errors["Name"]);
    }

    [Fact]
    public void Success_maps_to_200_204_and_201()
    {
        Assert.IsType<NoContent>(Result.Ok().ToHttpResult());
        Assert.IsType<Ok<int>>(Result.Ok(5).ToHttpResult());

        var created = Assert.IsType<Created<int>>(Result.Ok(5).ToCreatedHttpResult(id => $"/things/{id}"));
        Assert.Equal("/things/5", created.Location);
    }

    [Theory]
    [InlineData(ErrorKind.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(ErrorKind.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ErrorKind.Forbidden, StatusCodes.Status403Forbidden)]
    [InlineData(ErrorKind.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ErrorKind.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ErrorKind.Locked, StatusCodes.Status423Locked)]
    [InlineData(ErrorKind.TooManyRequests, StatusCodes.Status429TooManyRequests)]
    [InlineData(ErrorKind.BadGateway, StatusCodes.Status502BadGateway)]
    public void App_error_kind_picks_the_status_and_code_goes_into_the_problem(ErrorKind kind, int status)
    {
        var httpResult = Result.Fail(new AppError("thing.broken", "Thing is broken.", kind)).ToHttpResult();

        var problem = Assert.IsType<ProblemHttpResult>(httpResult);
        Assert.Equal(status, problem.StatusCode);
        Assert.Equal("Thing is broken.", problem.ProblemDetails.Detail);
        Assert.Equal("thing.broken", problem.ProblemDetails.Extensions[ResultHttpMapper.CodeExtension]);
    }

    [Fact]
    public void Several_app_errors_are_all_listed_and_the_first_decides_status_and_code()
    {
        var httpResult = Result.Fail(
        [
            new AppError("profile.name_invalid", "Bad name.", ErrorKind.Validation),
            new AppError("profile.zone_invalid", "Bad zone.", ErrorKind.Validation),
        ]).ToHttpResult();

        var problem = Assert.IsType<ProblemHttpResult>(httpResult);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("profile.name_invalid", problem.ProblemDetails.Extensions[ResultHttpMapper.CodeExtension]);
        var listed = Assert.IsType<ProblemError[]>(problem.ProblemDetails.Extensions[ResultHttpMapper.ErrorsExtension]);
        Assert.Equal(["profile.name_invalid", "profile.zone_invalid"], listed.Select(e => e.Code));
    }

    [Fact]
    public void An_error_naming_a_block_is_listed_with_its_node_id_and_others_leave_it_out()
    {
        var named = new AppError("thing.invalid", "Bad block.", ErrorKind.Validation);
        named.Metadata.Add(AppError.NodeIdKey, "mcp_1");

        var problem = Assert.IsType<ProblemHttpResult>(
            Result.Fail([named, new AppError("thing.other", "Other.", ErrorKind.Validation)]).ToHttpResult());
        var listed = Assert.IsType<ProblemError[]>(problem.ProblemDetails.Extensions[ResultHttpMapper.ErrorsExtension]);
        var json = System.Text.Json.JsonSerializer.Serialize(listed, WebJson);

        Assert.Equal(["mcp_1", null], listed.Select(e => e.NodeId));
        Assert.Contains("\"nodeId\":\"mcp_1\"", json, StringComparison.Ordinal);
        Assert.Equal(1, json.Split("nodeId").Length - 1);

        var single = Assert.IsType<ProblemHttpResult>(Result.Fail(named).ToHttpResult());
        Assert.Equal("mcp_1", Assert.IsType<ProblemError[]>(single.ProblemDetails.Extensions[ResultHttpMapper.ErrorsExtension])[0].NodeId);
    }

    [Fact]
    public void A_single_app_error_has_no_list()
    {
        var problem = Assert.IsType<ProblemHttpResult>(
            Result.Fail(new AppError("thing.broken", "Thing is broken.", ErrorKind.Conflict)).ToHttpResult());

        Assert.False(problem.ProblemDetails.Extensions.ContainsKey(ResultHttpMapper.ErrorsExtension));
    }
}
