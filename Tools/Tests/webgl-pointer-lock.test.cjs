const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

function setup(requestMode = 'sync') {
  class Target {
    listeners = {};
    addEventListener(type, listener) { (this.listeners[type] ??= []).push(listener); }
    dispatchEvent(event) {
      event.preventDefault ??= () => { event.defaultPrevented = true; };
      for (const listener of this.listeners[event.type] ?? []) listener(event);
      return event;
    }
    emit(type, values = {}) { return this.dispatchEvent({ type, ...values }); }
  }
  const document = new Target(), window = new Target(), canvas = new Target();
  let requests = 0, exits = 0, reject;
  document.hidden = false;
  document.pointerLockElement = null;
  document.exitPointerLock = () => { exits++; document.pointerLockElement = null; document.emit('pointerlockchange'); };
  const acquire = () => { document.pointerLockElement = canvas; document.emit('pointerlockchange'); };
  canvas.focus = () => {};
  canvas.requestPointerLock = () => {
    requests++;
    if (requestMode === 'throw') throw new Error('Sandbox denied');
    if (requestMode === 'reject') return new Promise((_, fail) => { reject = fail; });
    if (requestMode === 'sync') acquire();
  };
  const library = {};
  const context = vm.createContext({
    document, window, Module: { canvas }, LibraryManager: { library },
    mergeInto: Object.assign, console: { warn() {} },
    CustomEvent: class { constructor(type, options) { this.type = type; Object.assign(this, options); } }
  });
  vm.runInContext(fs.readFileSync(path.join(__dirname, '../../Assets/Plugins/WebGL/TssPointerLock.jslib'), 'utf8'), context);
  context.TssPointerLock = library.$TssPointerLock;
  library.TssPointerLock_Init();
  return { document, window, canvas, library, acquire, reject: () => reject(new Error('Denied')),
    get requests() { return requests; }, get exits() { return exits; },
    press: () => canvas.emit('mousedown', { button: 2 }),
    release: () => document.emit('mouseup', { button: 2 }),
    allowed: value => library.TssPointerLock_SetAllowed(value),
    active: () => !!library.TssPointerLock_IsActive() };
}

test('captures only RMB when gameplay allows it, suppresses canvas context menu', () => {
  const s = setup();
  s.press(); assert.equal(s.requests, 0);
  s.allowed(true);
  s.canvas.emit('mousedown', { button: 0 }); assert.equal(s.requests, 0);
  s.press(); assert.equal(s.requests, 1); assert.equal(s.active(), true);
  assert.equal(s.canvas.emit('contextmenu').defaultPrevented, true);
  s.release(); assert.equal(s.active(), false); assert.equal(s.exits, 1);
});

for (const reason of ['escape', 'blur', 'hidden', 'pagehide', 'browser', 'ui', 'missed mouseup']) {
  test(`${reason} releases capture and requires a fresh RMB press`, () => {
    const s = setup(); s.allowed(true); s.press();
    if (reason === 'escape') s.document.emit('keydown', { key: 'Escape' });
    if (reason === 'blur' || reason === 'pagehide') s.window.emit(reason);
    if (reason === 'hidden') { s.document.hidden = true; s.document.emit('visibilitychange'); s.document.hidden = false; }
    if (reason === 'browser') { s.document.pointerLockElement = null; s.document.emit('pointerlockchange'); }
    if (reason === 'ui') { s.allowed(false); s.allowed(true); }
    if (reason === 'missed mouseup') s.document.emit('mousemove', { buttons: 0 });
    assert.equal(s.active(), false);
    s.allowed(true); assert.equal(s.requests, 1);
    s.release(); s.press(); assert.equal(s.active(), true);
  });
}

for (const reason of ['release', 'ui', 'blur']) {
  test(`late asynchronous acquisition after ${reason} immediately exits`, () => {
    const s = setup('pending'); s.allowed(true); s.press();
    if (reason === 'release') s.release();
    if (reason === 'ui') s.allowed(false);
    if (reason === 'blur') s.window.emit('blur');
    s.acquire(); assert.equal(s.active(), false); assert.equal(s.document.pointerLockElement, null);
  });
}

test('sandbox exceptions and pointerlockerror restore cursor access with one warning', () => {
  const s = setup('throw'); let warnings = 0;
  s.canvas.addEventListener('tss-pointer-lock-error', () => warnings++);
  s.allowed(true); s.press(); s.document.emit('pointerlockerror');
  assert.equal(s.active(), false); assert.equal(warnings, 1);
});

test('Promise rejection is handled without an unhandled rejection', async () => {
  const s = setup('reject'); s.allowed(true); s.press(); s.reject();
  await Promise.resolve(); assert.equal(s.active(), false);
});

test('initialization is idempotent and hidden pages cannot request capture', () => {
  const s = setup(); s.library.TssPointerLock_Init(); s.allowed(true);
  s.document.hidden = true; s.press(); assert.equal(s.requests, 0);
  s.document.hidden = false; s.press(); assert.equal(s.requests, 1);
});
