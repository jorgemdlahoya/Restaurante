import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach } from 'vitest';

// jsdom no implementa la apertura ni el cierre de `<dialog>`. Algunas pruebas corren sin DOM.
if (typeof HTMLDialogElement !== 'undefined') {
  const dialogo = HTMLDialogElement.prototype;
  dialogo.showModal ??= function (this: HTMLDialogElement) {
    this.setAttribute('open', '');
  };
  dialogo.close ??= function (this: HTMLDialogElement) {
    if (!this.hasAttribute('open')) return;
    this.removeAttribute('open');
    this.dispatchEvent(new Event('close'));
  };
}

// Con `globals: false` Testing Library no registra su limpieza automática.
afterEach(() => {
  cleanup();
});
