// The API rate limiters are per client IP (all browser traffic reaches the API from the MVC container),
// logout revokes the session's refresh token, and one browser process is easier to debug: run sequentially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
