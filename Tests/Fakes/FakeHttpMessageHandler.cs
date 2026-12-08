namespace Tests.Fakes
{
    internal sealed record SentHttpRequest(
        HttpMethod Method,
        Uri? RequestUri,
        string? Authorization,
        string? Body);

    internal class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _respond;

        public FakeHttpMessageHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        public List<SentHttpRequest> SentRequests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var authorization = request.Headers.TryGetValues("Authorization", out var values)
                ? values.Single()
                : null;

            SentRequests.Add(new SentHttpRequest(request.Method, request.RequestUri, authorization, body));

            return await _respond(cancellationToken);
        }
    }
}
