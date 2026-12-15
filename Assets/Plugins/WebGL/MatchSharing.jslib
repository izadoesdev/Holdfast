mergeInto(LibraryManager.library, {
  $fieldSummaries: { controller: null },
  FieldSharingAllowed: function () {
    return !navigator.globalPrivacyControl && navigator.doNotTrack !== '1' &&
      navigator.doNotTrack !== 'yes' && window.doNotTrack !== '1';
  },
  FieldStopSharing__deps: ['$fieldSummaries'],
  FieldStopSharing: function () {
    if (fieldSummaries.controller) fieldSummaries.controller.abort();
    fieldSummaries.controller = null;
  },
  FieldShareMatch__deps: ['$fieldSummaries'],
  FieldShareMatch: function (endpoint, message) {
    var controller = fieldSummaries.controller || (fieldSummaries.controller = new AbortController());
    var request = new AbortController();
    function cancel() { request.abort(); }
    controller.signal.addEventListener('abort', cancel);
    var timer = setTimeout(cancel, 10000);
    fetch(UTF8ToString(endpoint), {
      method: 'POST', credentials: 'omit', referrerPolicy: 'no-referrer', redirect: 'error',
      headers: { 'Content-Type': 'application/json' }, body: UTF8ToString(message), signal: request.signal
    }).then(function (response) {
      if (!response.ok) throw new Error();
      return response.json();
    }).then(function (receipt) {
      if (receipt['status'] !== 'success' || receipt['count'] !== 1) throw new Error();
    }).catch(function () {
      if (!controller.signal.aborted) console.warn('Could not confirm delivery of the match summary.');
    }).finally(function () {
      clearTimeout(timer);
      controller.signal.removeEventListener('abort', cancel);
    });
  }
});
