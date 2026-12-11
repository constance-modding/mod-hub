(function () {
  var open = function () { return document.querySelector('.lightbox:target'); };
  var close = function () { location.hash = 'screenshots'; };
  document.addEventListener('keydown', function (e) {
    var box = open();
    if (!box) return;
    if (e.key === 'Escape') { close(); return; }
    var nav = box.querySelector(e.key === 'ArrowLeft' ? '.lightbox-nav.prev' : e.key === 'ArrowRight' ? '.lightbox-nav.next' : null);
    if (nav) nav.click();
  });
  document.addEventListener('click', function (e) {
    if (e.target.classList && (e.target.classList.contains('lightbox') || e.target.tagName === 'FIGURE')) close();
  });
})();
