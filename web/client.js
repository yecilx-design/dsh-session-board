/**
 * DSH 会话浮窗 — Client 半。
 * 1) 轮询 /dsh-session-board/activate 打开会话（配原生窗口点击）；
 * 2) 在 DSH「设置 › 会话浮窗」注册设置面板（读写 /dsh-session-board/settings）。
 */
window.__ModuleLoader__.load({
  id: '@yecilx-design/dsh-session-board',
  factory(require) {
    var log = function (m) { try { console.log('[dsh-session-board]', m); } catch (e) { } };
    var React = require('react');

    function resolveWorkspace(ctx) {
      try { if (ctx.uiWorkspace && typeof ctx.uiWorkspace.openSession === 'function') return ctx.uiWorkspace; } catch (e) { }
      try {
        if (typeof ctx.get === 'function') {
          var w = ctx.get('uiWorkspace') || ctx.get('workspace');
          if (w && typeof w.openSession === 'function') return w;
        }
      } catch (e) { }
      return null;
    }
    function openSession(ctx, id) {
      var ws = resolveWorkspace(ctx);
      if (ws) { try { ws.openSession(id); return true; } catch (e) { } }
      try { if (ctx.sessions && typeof ctx.sessions.open === 'function') { ctx.sessions.open(id); return true; } } catch (e) { }
      return false;
    }

    // —— 设置页组件 ——
    function SettingsView() {
      var h = React.createElement;
      var st = React.useState(null); var s = st[0], setS = st[1];
      React.useEffect(function () {
        fetch('/dsh-session-board/settings', { headers: { accept: 'application/json' } })
          .then(function (r) { return r.ok ? r.json() : null; })
          .then(function (j) { if (j) setS(j); })
          .catch(function () { });
      }, []);
      if (!s) return h('div', { style: { padding: '12px', opacity: 0.6 } }, '加载中…');
      function update(patch) {
        var next = Object.assign({}, s, patch); setS(next);
        fetch('/dsh-session-board/settings', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(next) }).catch(function () { });
      }
      function row(labelText, el) {
        return h('div', { style: { display: 'flex', alignItems: 'center', gap: '12px', margin: '8px 0' } },
          h('div', { style: { width: '150px', opacity: 0.85 } }, labelText), el);
      }
      function num(k, a, b) { return h('input', { type: 'number', value: s[k], min: a, max: b, onChange: function (e) { update({ [k]: Number(e.target.value) }); }, style: { width: '90px' } }); }
      function sel(k, opts) { return h('select', { value: s[k], onChange: function (e) { update({ [k]: e.target.value }); } }, opts.map(function (o) { return h('option', { value: o[0], key: o[0] }, o[1]); })); }
      function chk(k) { return h('input', { type: 'checkbox', checked: !!s[k], onChange: function (e) { update({ [k]: e.target.checked }); } }); }
      return h('div', { style: { padding: '4px 2px' } },
        h('div', { style: { fontWeight: 600, marginBottom: '4px' } }, '灵动岛设置'),
        h('div', { style: { opacity: 0.6, fontSize: '12px', marginBottom: '8px' } }, '浮窗/看板显示的会话与行为。改动即时生效（形态类会重载一次浮窗）。'),
        row('启用灵动岛 / 看板', chk('enabled')),
        row('隐藏超过(小时,0=不限)', num('maxAgeHours', 0, 720)),
        row('最多显示条数', num('maxRows', 1, 50)),
        row('提示音', sel('sound', [['off', '关闭'], ['attention', '仅等你处理'], ['all', '等你+完成']])),
        row('只看关注', chk('onlyFollowed')),
        row('窗口形态', sel('mode', [['island', '浮窗胶囊'], ['full', '整窗看板']])),
        (s.mode === 'island' ? row('停靠位置', sel('islandDock', [['', '自由浮动'], ['top', '吸顶边'], ['left', '吸左边'], ['right', '吸右边']])) : null)
      );
    }

    return {
      inject: ['sessions', 'locale', 'slots'],
      apply: function (ctx) {
        var stopped = false;
        var last = null;
        function poll() {
          if (stopped) return;
          var p;
          try { p = fetch('/dsh-session-board/activate', { headers: { accept: 'application/json' } }); }
          catch (e) { p = null; }
          if (!p || typeof p.then !== 'function') { setTimeout(poll, 1500); return; }
          p.then(function (res) { return res && res.ok ? res.json() : null; })
            .then(function (j) {
              if (!j) return;
              if (j.id && j.id !== last) { last = j.id; var ok = openSession(ctx, j.id); log('activate ' + j.id + ' ok=' + ok); }
              else if (!j.id) { last = null; }
            })
            .catch(function () { })
            .then(function () { setTimeout(poll, 900); });
        }
        setTimeout(poll, 1200);
        try { ctx.effect(function () { return function () { stopped = true; }; }); } catch (e) { }

        // 设置面板注册到 DSH「设置」页
        try {
          if (React && React.createElement && ctx.slots && typeof ctx.slots.inject === 'function') {
            ctx.slots.inject('settings.section', function () {
              return ctx.slots.register({
                name: 'settings.section',
                id: 'dsh-session-board',
                order: 46,
                label: function () { return '灵动岛设置'; },
              }, function () { return React.createElement(SettingsView, null); });
            });
          }
        } catch (e) { log('settings slot ' + (e && e.message)); }
      },
    };
  },
});
