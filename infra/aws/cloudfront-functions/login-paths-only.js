// Only what the login needs of Keycloak is public: not the admin console nor the master realm. The path arrives as it was
// sent, so only plain characters pass: an encoded one (%2e, %2f) could mean another path to the server.
function handler(event) {
  var uri = event.request.uri;
  var allowed = /^\/auth\/(realms\/core-banking|resources)(\/[A-Za-z0-9._@~-]+)+$/;

  if (allowed.test(uri) && !uri.includes('..')) {
    return event.request;
  }

  return { statusCode: 403, statusDescription: 'Forbidden' };
}
