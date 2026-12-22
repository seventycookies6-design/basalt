'use strict';
/*
 * Runs the real licence server against an in-memory Stripe, so purchase flows
 * can be exercised without keys or a network. Used as:
 *
 *   require(<this file>)(async ({ world, post, ... }) => { ...; return result; })
 *
 * with Server/ as the working directory. The result is printed as the last
 * line of stdout, as JSON.
 */
const path = require('path');
const Module = require('module');

const serverDir = process.cwd();
const clone = (v) => (v === undefined ? v : JSON.parse(JSON.stringify(v)));

const world = { sessions: {}, payments: {}, subscriptions: {}, customers: {}, idempotent: {} };

/** `world.down = true` is a Stripe outage; `'search'` breaks only its search. */
function answer(kind) {
  if (world.down === true || (world.down && world.down === kind)) throw new Error('Stripe is down');
}

function find(table, id) {
  answer('retrieve');
  if (!world[table][id]) {
    throw Object.assign(new Error(`No such ${table}: ${id}`), { statusCode: 404 });
  }
  return world[table][id];
}

/** Stripe merges metadata on update. */
function patch(table, id, params) {
  const object = find(table, id);
  object.metadata = { ...object.metadata, ...params.metadata };
  return clone(object);
}

function byMetadata(table, query) {
  answer('search');
  const [, name, value] = /metadata\['(\w+)'\]:'([^']*)'/.exec(query);
  return { data: clone(Object.values(world[table]).filter((o) => o.metadata?.[name] === value)) };
}

function list(table, keep) {
  answer('list');
  return { data: clone(Object.values(world[table]).filter(keep)) };
}

class FakeStripe {
  constructor() {
    this.checkout = {
      sessions: {
        retrieve: async (id, { expand = [] } = {}) => {
          const session = clone(find('sessions', id));
          if (expand.length && session.payment_intent) {
            session.payment_intent = clone(find('payments', session.payment_intent));
          }
          if (expand.length && session.customer) {
            session.customer = clone(find('customers', session.customer));
          }
          if (expand.length && session.subscription) {
            session.subscription = clone(find('subscriptions', session.subscription));
          }
          return session;
        },
        update: async (id, params) => patch('sessions', id, params),
      },
    };
    this.paymentIntents = {
      search: async ({ query }) => byMetadata('payments', query),
      list: async ({ customer }) => list('payments', (p) => p.customer === customer),
      retrieve: async (id) => clone(find('payments', id)),
      update: async (id, params) => patch('payments', id, params),
    };
    this.subscriptions = {
      search: async ({ query }) => byMetadata('subscriptions', query),
      list: async ({ customer }) => list('subscriptions', (s) => s.customer === customer),
      retrieve: async (id) => clone(find('subscriptions', id)),
      update: async (id, params) => patch('subscriptions', id, params),
    };
    this.customers = {
      search: async ({ query }) => byMetadata('customers', query),
      list: async ({ email }) => list('customers', (c) => c.email === email),
      retrieve: async (id) => clone(find('customers', id)),
      update: async (id, params) => patch('customers', id, params),
      create: async (params, { idempotencyKey } = {}) => {
        const existing = world.idempotent[idempotencyKey];
        if (existing) return clone(world.customers[existing]);
        const id = `cus_new_${Object.keys(world.customers).length + 1}`;
        world.customers[id] = { id, metadata: {}, ...params };
        if (idempotencyKey) world.idempotent[idempotencyKey] = id;
        return clone(world.customers[id]);
      },
    };
    // Signature checking is Stripe's code and is covered by tier 2.
    this.webhooks = { constructEvent: (body) => JSON.parse(body.toString()) };
  }
}

const load = Module._load;
Module._load = function (request, ...rest) {
  return request === 'stripe' ? FakeStripe : load.call(this, request, ...rest);
};

Object.assign(process.env, {
  PORT: '0',
  STRIPE_SECRET_KEY: 'sk_test_fake',
  STRIPE_PUBLISHABLE_KEY: 'pk_test_fake',
  STRIPE_PRICE_ID: 'price_fake',
  STRIPE_WEBHOOK_SECRET: 'whsec_fake',
});

module.exports = async function run(scenario) {
  const log = console.log;
  console.log = () => {};
  const app = require(path.join(serverDir, 'server.js'));
  const db = require(path.join(serverDir, 'db.js'));
  const listener = app.listen(0);
  await new Promise((resolve) => listener.once('listening', resolve));
  const base = `http://127.0.0.1:${listener.address().port}`;

  const call = async (route, body) => {
    const response = await fetch(base + route, body && {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    });
    return { http: response.status, ...(await response.json()) };
  };
  let events = 0;

  const result = await scenario({
    world,
    db,
    get: (route) => call(route),
    post: call,
    webhook: (type, object) =>
      call('/webhook', { id: `evt_${++events}`, type, data: { object } }),
    /** What a redeploy does to the database. */
    wipe: () => {
      const { DatabaseSync } = require('node:sqlite');
      const raw = new DatabaseSync(db.DB_PATH);
      raw.exec('DELETE FROM licenses; DELETE FROM devices; DELETE FROM webhook_events');
      raw.close();
    },
  });

  log(JSON.stringify(result));
  process.exit(0);
};
