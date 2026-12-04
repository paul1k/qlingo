// Language switch for privacy.html and terms.html: both languages are in the page,
// and legal.css hides the one that doesn't match <html lang>. A script in <head> has
// already set <html lang> from the saved choice, before the text is painted. The
// choice is shared with index.html through localStorage.
(function () {
  var root = document.documentElement;
  var buttons = document.querySelectorAll('.lang button');

  function apply(lang) {
    if (lang !== 'be') lang = 'en';
    root.lang = lang;
    document.title = root.getAttribute('data-title-' + lang) || document.title;
    buttons.forEach(function (b) { b.setAttribute('aria-pressed', String(b.dataset.lang === lang)); });
  }

  apply(root.lang);

  buttons.forEach(function (b) {
    b.addEventListener('click', function () {
      apply(b.dataset.lang);
      // The site shares its origin with other GitHub Pages projects, hence the prefix.
      try { localStorage.setItem('qlingo.lang', b.dataset.lang); } catch (e) {}
    });
  });
})();
