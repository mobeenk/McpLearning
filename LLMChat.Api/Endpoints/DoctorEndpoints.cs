using Microsoft.AspNetCore.Http.HttpResults;

namespace LLMChat.Api.Endpoints;

public static class DoctorEndpoints
{
    public static WebApplication MapDoctor(this WebApplication app)
    {
        app.MapPost("/doctor/consult", Handle)
            .WithName("ConsultDoctor")
            .WithSummary("Reserved endpoint for future doctor consultation implementation.");
        return app;
    }

    private static Results<JsonHttpResult<DoctorConsultationResponse>, BadRequest<DoctorConsultationError>> Handle(
        DoctorConsultationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return TypedResults.BadRequest(new DoctorConsultationError("Message is required."));

        return TypedResults.Json(
            new DoctorConsultationResponse(
                "NotImplemented",
                "Doctor consultation is not implemented yet.",
                Guid.NewGuid()),
            statusCode: StatusCodes.Status501NotImplemented);
    }
}

public sealed record DoctorConsultationRequest(string Message);
public sealed record DoctorConsultationResponse(string Status, string Message, Guid RequestId);
public sealed record DoctorConsultationError(string Message);
