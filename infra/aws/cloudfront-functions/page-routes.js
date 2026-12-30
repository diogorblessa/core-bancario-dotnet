// The routes belong to the application: an address that is not a file gets index.html.
function handler(event) {
  var request = event.request;
  var last = request.uri.split('/').pop();

  if (!last.includes('.')) {
    request.uri = '/index.html';
  }

  return request;
}
