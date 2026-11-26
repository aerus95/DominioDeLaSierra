(function (root) {
  function dialog() {
    return document.getElementById('admin-confirm');
  }

  function field(id) {
    return document.getElementById(id);
  }

  function focusable(container) {
    return Array.prototype.filter.call(
      container.querySelectorAll('button, [href], input, select, textarea, [tabindex]'),
      function (element) {
        return !element.disabled && element.tabIndex !== -1;
      });
  }

  function open(options) {
    var modal = dialog();
    if (!modal) return Promise.resolve(false);
    var title = field('admin-confirm-title');
    var message = field('admin-confirm-message');
    var subject = field('admin-confirm-subject');
    var consequence = field('admin-confirm-consequence');
    var error = field('admin-confirm-error');
    var cancel = field('admin-confirm-cancel');
    var confirm = field('admin-confirm-accept');
    var previous = document.activeElement;
    var busy = false;
    title.textContent = options.title || 'Confirmar eliminación';
    message.textContent = options.message || 'Esta acción no se puede deshacer.';
    subject.textContent = options.subject || '';
    subject.hidden = !options.subject;
    consequence.textContent = options.consequence || '';
    consequence.hidden = !options.consequence;
    error.hidden = true;
    error.textContent = '';
    confirm.textContent = options.confirmLabel || 'Eliminar';
    cancel.disabled = false;
    confirm.disabled = false;
    modal.hidden = false;

    function close(accepted) {
      if (busy && !accepted) return;
      modal.hidden = true;
      document.removeEventListener('keydown', onKey);
      modal.removeEventListener('click', onBackdrop);
      cancel.removeEventListener('click', onCancel);
      confirm.removeEventListener('click', onConfirm);
      if (previous && previous.focus) previous.focus();
    }

    function onCancel() {
      if (busy) return;
      close(false);
      settle(false);
    }

    function showError(text) {
      error.textContent = text || 'No se ha podido completar la eliminación.';
      error.hidden = false;
      cancel.focus();
    }

    function onConfirm() {
      if (busy) return;
      if (typeof options.onConfirm !== 'function') {
        close(true);
        settle(true);
        return;
      }
      busy = true;
      cancel.disabled = true;
      confirm.disabled = true;
      error.hidden = true;
      Promise.resolve()
        .then(function () { return options.onConfirm(); })
        .then(function (result) {
          busy = false;
          cancel.disabled = false;
          confirm.disabled = false;
          if (result && result.ok) {
            close(true);
            settle(true);
            return;
          }
          showError(result && result.message);
        })
        .catch(function () {
          busy = false;
          cancel.disabled = false;
          confirm.disabled = false;
          showError('No se ha podido contactar con el servidor.');
        });
    }

    function onKey(event) {
      if (event.key === 'Escape') {
        event.preventDefault();
        if (!busy) onCancel();
        return;
      }
      if (event.key !== 'Tab') return;
      var items = focusable(modal);
      if (items.length === 0) return;
      var first = items[0];
      var last = items[items.length - 1];
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    }

    function onBackdrop(event) {
      if (event.target === modal && !busy) onCancel();
    }

    var settle;
    var promise = new Promise(function (resolve) { settle = resolve; });
    cancel.addEventListener('click', onCancel);
    confirm.addEventListener('click', onConfirm);
    document.addEventListener('keydown', onKey);
    modal.addEventListener('click', onBackdrop);
    cancel.focus();
    return promise;
  }

  root.AdminConfirm = { open: open };
})(globalThis);
