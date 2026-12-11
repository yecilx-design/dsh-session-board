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
    var DSB_CSS = [
      '.dsb-wrap{padding:4px 2px;font-family:inherit}',
      '.dsb-card{border:1px solid var(--dsw-alias-border-l2,rgba(128,128,128,.35));background:var(--dsw-alias-bg-layer-3,rgba(128,128,128,.05));border-radius:10px;overflow:hidden}',
      '.dsb-row{display:flex;align-items:center;justify-content:space-between;gap:16px;padding:10px 14px;min-height:46px;box-sizing:border-box}',
      '.dsb-row+.dsb-row{border-top:1px solid var(--dsw-alias-border-l2,rgba(128,128,128,.35))}',
      '.dsb-rowText{display:flex;flex-direction:column;gap:2px;min-width:0;flex:1}',
      '.dsb-rowLabel{font-size:13px;font-weight:600;line-height:20px;color:var(--dsw-alias-label-primary,rgba(20,20,20,.9))}',
      '.dsb-rowHint{font-size:12px;line-height:16px;color:var(--dsw-alias-label-secondary,rgba(120,120,120,.9))}',
      '.dsb-switch{flex:none;position:relative;width:34px;height:20px;border-radius:999px;border:1px solid var(--dsw-alias-border-l2,rgba(128,128,128,.45));background:var(--dsw-alias-bg-layer-1,rgba(128,128,128,.2));cursor:pointer;padding:0;transition:background .15s ease}',
      '.dsb-switch.on{background:var(--dsw-alias-state-business-primary,#3b82f6);border-color:transparent}',
      '.dsb-knob{position:absolute;top:2px;left:2px;width:14px;height:14px;border-radius:50%;background:#fff;transition:left .15s ease}',
      '.dsb-switch.on .dsb-knob{left:16px}',
      '.dsb-select{border:1px solid var(--dsw-alias-border-l2,rgba(128,128,128,.4));background:var(--dsw-alias-bg-layer-1,rgba(255,255,255,.03));color:var(--dsw-alias-label-primary,rgba(20,20,20,.9));border-radius:8px;padding:5px 8px;font-size:13px;font-family:inherit}',
      '.dsb-input{border:1px solid var(--dsw-alias-border-l2,rgba(128,128,128,.4));background:var(--dsw-alias-bg-layer-1,rgba(255,255,255,.03));color:var(--dsw-alias-label-primary,rgba(20,20,20,.9));border-radius:8px;padding:5px 8px;font-size:13px;width:88px;font-family:inherit;box-sizing:border-box;text-align:right}'
    ].join('');
    function SettingsView() {
      var h = React.createElement;
      var st = React.useState(null); var s = st[0], setS = st[1];
      React.useEffect(function () {
        fetch('/dsh-session-board/settings', { headers: { accept: 'application/json' } })
          .then(function (r) { return r.ok ? r.json() : null; })
          .then(function (j) { if (j) setS(j); })
          .catch(function () { });
      }, []);
      React.useEffect(function () {
        try { if (!document.getElementById('dsb-style')) { var stl = document.createElement('style'); stl.id = 'dsb-style'; stl.textContent = DSB_CSS; document.head.appendChild(stl); } } catch (e) { }
      }, []);
      if (!s) return h('div', { className: 'dsb-wrap dsb-rowHint', style: { padding: '12px' } }, '加载中…');
      function update(patch) {
        var next = Object.assign({}, s, patch); setS(next);
        fetch('/dsh-session-board/settings', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(next) }).catch(function () { });
      }
      function textCol(label, hint) {
        return h('div', { className: 'dsb-rowText' }, h('div', { className: 'dsb-rowLabel' }, label), hint ? h('div', { className: 'dsb-rowHint' }, hint) : null);
      }
      function sw(k, label, hint) {
        return h('div', { className: 'dsb-row' }, textCol(label, hint),
          h('button', { type: 'button', role: 'switch', 'aria-checked': s[k] ? 'true' : 'false', 'aria-label': label, className: 'dsb-switch' + (s[k] ? ' on' : ''), onClick: function () { update({ [k]: !s[k] }); } }, h('span', { className: 'dsb-knob' })));
      }
      function selRow(k, label, opts, hint) {
        return h('div', { className: 'dsb-row' }, textCol(label, hint),
          h('select', { className: 'dsb-select', value: s[k], 'aria-label': label, onChange: function (e) { update({ [k]: e.target.value }); } }, opts.map(function (o) { return h('option', { value: o[0], key: o[0] }, o[1]); })));
      }
      function numRow(k, label, a, b, hint) {
        return h('div', { className: 'dsb-row' }, textCol(label, hint),
          h('input', { type: 'number', className: 'dsb-input', value: s[k], min: a, max: b, onChange: function (e) { update({ [k]: Number(e.target.value) }); } }));
      }
      return h('div', { className: 'dsb-wrap' },
        h('div', { className: 'dsb-card' },
          sw('enabled', '启用灵动岛 / 看板', '关闭后隐藏浮窗，Host 也不再拉起'),
          numRow('maxAgeHours', '隐藏超过（小时）', 0, 720, '0 = 不限制'),
          numRow('maxRows', '最多显示条数', 1, 50, null),
          selRow('sound', '提示音', [['off', '关闭'], ['attention', '仅等你处理'], ['all', '等你+完成']], null),
          sw('onlyFollowed', '只看关注', '只显示已标星的会话'),
          selRow('mode', '窗口形态', [['island', '浮窗胶囊'], ['full', '整窗看板']], null),
          (s.mode === 'island' ? selRow('islandDock', '停靠位置', [['', '自由浮动'], ['top', '吸顶边'], ['left', '吸左边'], ['right', '吸右边']], null) : null)
        )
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
