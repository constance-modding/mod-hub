(function () {
  var root = document.documentElement;
  var reduce = window.matchMedia('(prefers-reduced-motion: reduce)');
  var dirty = false;
  var dirtyMessage = '';

  var barTimer = 0;
  var barNode = null;
  function barEl() {
    if (!barNode) {
      barNode = document.createElement('div');
      barNode.id = 'nav-progress';
      barNode.setAttribute('aria-hidden', 'true');
    }
    if (!barNode.isConnected) document.documentElement.appendChild(barNode);
    return barNode;
  }

  barEl();

  function startProgress() {
    var bar = barEl();
    if (!bar) return;
    clearTimeout(barTimer);
    bar.className = '';
    void bar.offsetWidth;
    bar.className = 'run';
    barTimer = setTimeout(endProgress, 12000);
  }

  function endProgress() {
    var bar = barEl();
    clearTimeout(barTimer);
    if (!bar || bar.className !== 'run') return;
    bar.className = 'done';
    barTimer = setTimeout(function () { var el = barEl(); if (el) el.className = ''; }, 400);
  }

  var enterFlip = false;
  function replayEnter() {
    var main = document.getElementById('main');
    if (!main) return;
    enterFlip = !enterFlip;
    main.classList.remove('enter-a', 'enter-b');
    main.classList.add(enterFlip ? 'enter-a' : 'enter-b');
  }

  function isInternalNav(a, e) {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return false;
    if (a.target && a.target !== '_self') return false;
    if (a.hasAttribute('download') || a.getAttribute('data-enhance-nav') === 'false') return false;
    var href = a.getAttribute('href');
    if (!href || href.charAt(0) === '#') return false;
    var url;
    try { url = new URL(a.href, location.href); } catch (_) { return false; }
    if (url.origin !== location.origin) return false;
    if (url.pathname === location.pathname && url.search === location.search) return false;
    return true;
  }

  document.addEventListener('click', function (e) {
    var a = e.target.closest && e.target.closest('a[href]');
    if (a) {
      if (a.hasAttribute('data-keep-hash') && location.hash) {
        try {
          var url = new URL(a.href, location.href);
          var rv = url.searchParams.get('returnUrl');
          if (rv && rv.indexOf('#') < 0) {
            url.searchParams.set('returnUrl', rv + location.hash);
            a.href = url.pathname + url.search;
          }
        } catch (_) { }
      }
      if (a.hasAttribute('data-keep-scroll')) {
        try { sessionStorage.setItem('modhub.scroll', JSON.stringify({ path: location.pathname + location.search, y: window.scrollY })); } catch (_) { }
      }
      if (isInternalNav(a, e)) {
        if (dirty && !window.confirm(dirtyMessage || 'Unsaved changes')) {
          e.preventDefault();
          e.stopPropagation();
          return;
        }
        startProgress();
      }
    }

    var menus = document.querySelectorAll('details[data-menu][open]');
    for (var i = 0; i < menus.length; i++) {
      var m = menus[i];
      if (!m.contains(e.target)) { m.open = false; continue; }
      var item = e.target.closest('.menu a, .menu button, .menu-pop button');
      if (item) m.open = false;
    }
  }, true);

  document.addEventListener('submit', function (e) {
    var f = e.target;
    if (f && f.hasAttribute && f.hasAttribute('data-keep-hash') && location.hash) {
      var input = f.querySelector('input[name="returnUrl"]');
      if (input && input.value.indexOf('#') < 0) input.value += location.hash;
    }
    if (f && f.hasAttribute && f.hasAttribute('data-enhance')) startProgress();
  }, true);

  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape') return;
    var menus = document.querySelectorAll('details[data-menu][open]');
    for (var i = 0; i < menus.length; i++) menus[i].open = false;
  });

  document.addEventListener('input', function (e) {
    if (e.target.closest && e.target.closest('[data-dirty-scope]')) setDirty(true);
  });

  function setDirty(value) {
    dirty = value;
    var scope = document.querySelector('[data-dirty-scope]');
    dirtyMessage = scope ? scope.getAttribute('data-dirty-message') || '' : '';
    var dot = document.getElementById('unsaved-dot');
    if (dot) dot.hidden = !value;
  }

  window.addEventListener('beforeunload', function (e) {
    if (!dirty) return;
    e.preventDefault();
    e.returnValue = '';
  });

  window.addEventListener('popstate', endProgress);
  window.addEventListener('pageshow', endProgress);

  function onEnhancedLoad() {
    dirty = false;
    endProgress();
    replayEnter();
  }

  if (window.Blazor && Blazor.addEventListener) {
    Blazor.addEventListener('enhancedload', onEnhancedLoad);
  } else {
    document.addEventListener('DOMContentLoaded', function () {
      if (window.Blazor && Blazor.addEventListener) Blazor.addEventListener('enhancedload', onEnhancedLoad);
    });
  }

  try {
    var saved = JSON.parse(sessionStorage.getItem('modhub.scroll') || 'null');
    if (saved) {
      sessionStorage.removeItem('modhub.scroll');
      if (saved.path === location.pathname + location.search) {
        window.addEventListener('load', function () { window.scrollTo(0, saved.y); });
        window.scrollTo(0, saved.y);
      }
    }
  } catch (_) { }

  window.modhub = {
    setHeaderRating: function (average, text, label) {
      var stars = document.getElementById('hdr-stars');
      var out = document.getElementById('hdr-rating-text');
      if (stars) {
        stars.style.setProperty('--rating', String(Math.round(average * 100) / 100));
        stars.setAttribute('aria-label', label);
        stars.classList.remove('stars-bump');
        void stars.offsetWidth;
        stars.classList.add('stars-bump');
      }
      if (out) out.textContent = text;
    },
    focus: function (id) {
      var el = document.getElementById(id);
      if (!el) return;
      el.scrollIntoView({ block: 'center', behavior: reduce.matches ? 'auto' : 'smooth' });
      el.focus({ preventScroll: true });
    },
    reveal: function (id) {
      var el = document.getElementById(id);
      if (el) el.scrollIntoView({ block: 'center', behavior: reduce.matches ? 'auto' : 'smooth' });
    },
    setDirty: setDirty
  };
})();
