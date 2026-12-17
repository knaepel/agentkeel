namespace AgentKeel.Core.Mcp;

/// <summary>
/// A public OAuth client registered with the authorization server in advance, for servers that refuse
/// dynamic client registration. It holds no secret.
/// </summary>
/// <param name="CallbackPort">Fixed port of the local sign-in callback, when the registration needs one.</param>
public sealed record OAuthClient(string ClientId, int? CallbackPort = null);
