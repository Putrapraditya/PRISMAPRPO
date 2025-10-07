(function () {
  const ready = (callback) => {
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', callback, { once: true });
    } else {
      callback();
    }
  };

  const addClasses = (element, classes) => {
    classes.split(' ').forEach((cls) => {
      if (cls) {
        element.classList.add(cls);
      }
    });
  };

  const enhanceTables = () => {
    document.querySelectorAll('table').forEach((table) => {
      addClasses(table, 'min-w-full text-left align-middle text-sm');

      const existingWrapper = table.closest('.responsive-scroll, .table-responsive');
      if (existingWrapper) {
        existingWrapper.classList.add('responsive-scroll');
      } else {
        const wrapper = document.createElement('div');
        wrapper.className = 'responsive-scroll';
        table.parentNode.insertBefore(wrapper, table);
        wrapper.appendChild(table);
      }
    });

    document.querySelectorAll('.table-responsive').forEach((wrapper) => {
      wrapper.classList.add('responsive-scroll');
    });
  };

  const enhanceForms = () => {
    document.querySelectorAll('form').forEach((form) => {
      if (!form.classList.contains('no-responsive-form')) {
        addClasses(form, 'space-y-4 sm:space-y-6');
      }
    });

    const selector = 'input[type="text"], input[type="number"], input[type="email"], input[type="password"], input[type="search"], input[type="tel"], input[type="date"], input[type="time"], input[type="datetime-local"], select, textarea';
    document.querySelectorAll(selector).forEach((control) => {
      if (!control.classList.contains('no-responsive-control')) {
        addClasses(control, 'w-full rounded-lg border border-gray-300 focus:outline-none focus:ring-2 focus:ring-blue-500 focus:border-blue-500');
      }
    });

    document.querySelectorAll('.row, .form-row, .form-grid').forEach((row) => {
      if (!row.classList.contains('responsive-form-grid')) {
        row.classList.add('responsive-form-grid');
      }
    });

    document.querySelectorAll('.form-group').forEach((group) => {
      addClasses(group, 'space-y-2');

      const label = group.querySelector('label');
      if (label) {
        addClasses(label, 'text-sm font-medium text-gray-700');
      }
    });
  };

  const enhanceCards = () => {
    document.querySelectorAll('.card, .panel, .box').forEach((card) => {
      addClasses(card, 'rounded-xl shadow-md border border-gray-100 bg-white/90 backdrop-blur');
    });
  };

  const enhanceLegacyLayouts = () => {
    document.querySelectorAll('.container, .container-fluid').forEach((container) => {
      addClasses(container, 'mx-auto w-full px-4 sm:px-6');
    });

    document
      .querySelectorAll('.content-wrapper, .content, .main-content, .page-container, .page-wrapper')
      .forEach((wrapper) => {
        addClasses(wrapper, 'flex flex-col gap-6');
      });

    document.querySelectorAll('.list-group').forEach((list) => {
      addClasses(list, 'flex flex-col gap-2 w-full');
    });

    document.querySelectorAll('.list-group-item').forEach((item) => {
      addClasses(item, 'rounded-xl border border-slate-200/80 bg-white px-4 py-3 flex flex-wrap items-center gap-3 justify-between');
    });

    document.querySelectorAll('.pagination').forEach((pagination) => {
      addClasses(pagination, 'flex flex-wrap items-center gap-2');
    });

    document.querySelectorAll('.page-link').forEach((link) => {
      addClasses(link, 'inline-flex items-center justify-center rounded-xl border border-slate-300/80 px-3 py-2 text-sm font-medium transition-colors duration-200');
    });

    document.querySelectorAll('.breadcrumb').forEach((breadcrumb) => {
      addClasses(breadcrumb, 'flex flex-wrap items-center gap-2 text-sm text-slate-500');
    });

    document.querySelectorAll('.breadcrumb-item').forEach((crumb) => {
      addClasses(crumb, 'inline-flex items-center gap-2');
    });

    document.querySelectorAll('.nav-tabs').forEach((tabs) => {
      addClasses(tabs, 'flex flex-wrap items-center gap-2 border-b border-slate-200 pb-2');
    });

    document.querySelectorAll('.nav-tabs .nav-link').forEach((link) => {
      addClasses(link, 'inline-flex items-center gap-2 rounded-t-xl border border-transparent px-4 py-2 text-sm font-medium text-slate-600 hover:text-blue-600 hover:border-slate-200 transition-colors');
    });

    document.querySelectorAll('.nav-tabs .nav-link.active').forEach((link) => {
      addClasses(link, 'bg-white border-slate-200 border-b-white text-blue-600');
    });

    document.querySelectorAll('.tab-content').forEach((content) => {
      addClasses(content, 'bg-white border border-slate-200 rounded-b-2xl p-4 sm:p-6 w-full');
    });

    document.querySelectorAll('.modal-dialog').forEach((dialog) => {
      addClasses(dialog, 'w-full max-w-3xl px-4 sm:px-6');
    });

    document.querySelectorAll('.modal-content').forEach((content) => {
      addClasses(content, 'rounded-2xl shadow-2xl border border-slate-200/80');
    });

    document.querySelectorAll('.modal-header').forEach((header) => {
      addClasses(header, 'flex flex-wrap items-center gap-3 border-b border-slate-200 px-4 py-3 sm:px-6');
    });

    document.querySelectorAll('.modal-body').forEach((body) => {
      addClasses(body, 'p-4 sm:p-6 space-y-4 overflow-y-auto');
    });

    document.querySelectorAll('.modal-footer').forEach((footer) => {
      addClasses(footer, 'flex flex-wrap items-center justify-end gap-3 border-t border-slate-200 px-4 py-3 sm:px-6');
    });
  };

  ready(() => {
    enhanceTables();
    enhanceForms();
    enhanceCards();
    enhanceLegacyLayouts();

    const observer = new MutationObserver((mutations) => {
      for (const mutation of mutations) {
        if (mutation.type === 'childList' && mutation.addedNodes.length > 0) {
          enhanceTables();
          enhanceForms();
          enhanceCards();
          enhanceLegacyLayouts();
          break;
        }
      }
    });

    observer.observe(document.body, { childList: true, subtree: true });
  });
})();
