/* BidPit front end.
 *
 * Two jobs: keep every countdown ticking locally, and reconcile prices against the
 * server on a poll. The poll is deliberately cheap - one request for every lot on
 * screen - and backs off when the tab is hidden so an idle background tab costs nothing.
 */
var BidPit = (function ($) {
    'use strict';

    var POLL_MS = 2000;
    var HIDDEN_POLL_MS = 15000;

    var watched = [];
    var pollTimer = null;

    var money = new Intl.NumberFormat(undefined, {
        style: 'currency',
        currency: 'USD',
        maximumFractionDigits: 0
    });

    // ---- countdowns ---------------------------------------------------------

    function formatRemaining(ms) {
        if (ms <= 0) {
            return 'Closed';
        }

        var totalSeconds = Math.floor(ms / 1000);
        var days = Math.floor(totalSeconds / 86400);
        var hours = Math.floor((totalSeconds % 86400) / 3600);
        var minutes = Math.floor((totalSeconds % 3600) / 60);
        var seconds = totalSeconds % 60;

        if (days > 0) {
            return days + 'd ' + hours + 'h';
        }

        if (hours > 0) {
            return hours + 'h ' + pad(minutes) + 'm';
        }

        return pad(minutes) + ':' + pad(seconds);
    }

    function pad(n) {
        return n < 10 ? '0' + n : String(n);
    }

    function tickCountdowns() {
        var now = Date.now();

        $('[data-countdown]').each(function () {
            var $el = $(this);
            var endsAt = parseInt($el.attr('data-countdown'), 10);
            var remaining = endsAt - now;

            $el.text(formatRemaining(remaining));

            // Under a minute the lot is in anti-snipe territory: make that visible,
            // because it is the moment the auction rules actually bite.
            $el.toggleClass('urgent', remaining > 0 && remaining < 60000);
            $el.toggleClass('closed', remaining <= 0);
        });
    }

    // ---- live reconciliation ------------------------------------------------

    function visibleLotIds() {
        var ids = watched.slice();

        $('[data-lot]').each(function () {
            var id = parseInt($(this).attr('data-lot'), 10);

            if (id && ids.indexOf(id) === -1) {
                ids.push(id);
            }
        });

        return ids;
    }

    function poll() {
        var ids = visibleLotIds();

        if (ids.length === 0) {
            return schedule();
        }

        $.getJSON('/Auctions/Live', { ids: ids.join(',') })
            .done(function (states) {
                $.each(states, function (_, state) {
                    apply(state);
                });
            })
            .always(schedule);
    }

    function schedule() {
        clearTimeout(pollTimer);
        pollTimer = setTimeout(poll, document.hidden ? HIDDEN_POLL_MS : POLL_MS);
    }

    function apply(state) {
        var $scopes = $('[data-lot="' + state.id + '"]');

        if ($scopes.length === 0) {
            return;
        }

        $scopes.each(function () {
            var $scope = $(this);
            var $price = $scope.find('[data-price]');
            var next = money.format(state.currentPrice);

            if ($price.length && $price.text() !== next) {
                $price.text(next);
                flash($price);
            }

            $scope.find('[data-bidcount]').text(state.bidCount);
            $scope.find('[data-nextbid]').text(money.format(state.nextValidBid));

            var $countdown = $scope.find('[data-countdown]');
            if ($countdown.length) {
                $countdown.attr('data-countdown', state.endsAtUnixMs);
            }

            var $reserve = $scope.find('[data-reserve]');
            if ($reserve.length) {
                $reserve.toggleClass('reserve-met', state.reserveMet);
            }

            // Keep the minimum on the bid input in step with the live price, but never
            // stamp over a value the visitor is in the middle of typing.
            var $input = $scope.find('#maxAmount');
            if ($input.length && !$input.is(':focus')) {
                $input.attr('min', state.nextValidBid);

                if (parseFloat($input.val()) < state.nextValidBid) {
                    $input.val(Math.ceil(state.nextValidBid));
                }
            }
        });

        tickCountdowns();
    }

    function flash($el) {
        $el.removeClass('flash');

        // Force a reflow so the animation restarts on a rapid second change.
        void $el[0].offsetWidth;

        $el.addClass('flash');
    }

    // ---- bidding ------------------------------------------------------------

    function bindBidForm() {
        $(document).on('submit', '#bid-form', function (e) {
            e.preventDefault();

            var $form = $(this);
            var $button = $form.find('button[type="submit"]');
            var minBid = parseFloat($form.find('#maxAmount').attr('data-min-bid'));
            var value = parseFloat($form.find('#maxAmount').val());

            if (isNaN(value) || value < minBid) {
                toast('Your maximum must be at least ' + money.format(minBid) + '.', 'warn');
                return;
            }

            $button.prop('disabled', true).text('Placing...');

            $.post($form.attr('action'), $form.serialize())
                .done(function (html) {
                    // The server re-renders the whole panel, so there is exactly one
                    // place that decides what a bid state looks like.
                    $('#bid-panel').html(html);
                    tickCountdowns();

                    var $message = $('#bid-panel .bid-message');
                    if ($message.length) {
                        toast($message.text().trim(), $message.hasClass('bid-rejected') ? 'warn' : 'ok');
                    }
                })
                .fail(function () {
                    toast('That bid did not go through. Please try again.', 'warn');
                    $button.prop('disabled', false).text('Place bid');
                });
        });
    }

    // ---- toasts -------------------------------------------------------------

    function toast(message, kind) {
        var $toast = $('<div/>', {
            'class': 'toast toast-' + (kind || 'ok'),
            text: message
        });

        $('#toast-stack').append($toast);

        setTimeout(function () {
            $toast.addClass('toast-out');
            setTimeout(function () {
                $toast.remove();
            }, 400);
        }, 4200);
    }

    // ---- boot ---------------------------------------------------------------

    $(function () {
        tickCountdowns();
        setInterval(tickCountdowns, 1000);

        bindBidForm();
        schedule();

        // Coming back to the tab should show current prices immediately, not after
        // the long hidden-tab interval elapses.
        $(document).on('visibilitychange', function () {
            if (!document.hidden) {
                poll();
            }
        });
    });

    return {
        watchLot: function (id) {
            if (watched.indexOf(id) === -1) {
                watched.push(id);
            }
        },
        toast: toast
    };
})(jQuery);
