// The same headers as frontend/nginx.aws-rehearsal.conf, plus HSTS. Only for the page: Keycloak sends its own, and this
// policy would block the scripts of its login form.
function handler(event) {
  var headers = event.response.headers;

  headers['content-security-policy'] = {
    value: "default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'",
  };
  headers['strict-transport-security'] = { value: 'max-age=31536000' };
  headers['x-content-type-options'] = { value: 'nosniff' };
  headers['referrer-policy'] = { value: 'same-origin' };

  return event.response;
}
