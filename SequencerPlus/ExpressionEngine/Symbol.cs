using NINA.Astrometry;
using NINA.Core.Utility;
using NINA.Plugin.Interfaces;
using NINA.Plugin.Messaging;
using NINA.Profile.Interfaces;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    /// <summary>
    /// Target Scheduler messaging shim — all remaining v3 Symbol/Expr machinery
    /// was deleted in the v4 migration.  This file keeps only the pieces the
    /// Target Scheduler plugin still feeds (TS_WaitStart, TS_TargetName, etc.)
    /// pending Tom's plan for v4 TS integration.  Once that lands, this file
    /// can disappear entirely.
    /// </summary>
    public static class Symbol {

        public class Keys : Dictionary<string, object> { }

        public class VariableMessage {
            public object value;
            public DateTimeOffset? expiration;

            public VariableMessage(object value, DateTimeOffset? expiration) {
                this.value = value;
                this.expiration = expiration;
            }
        }

        public static Keys MessageKeys { get; } = new Keys();

        public static ISubscriber SequencerPlusSubscriber { get; set; }

        private static IMessageBroker MessageBroker;
        private static IProfileService ProfileService;

        public class Subscriber : ISubscriber {
            Task ISubscriber.OnMessageReceived(IMessage message) {
                Logger.Info("Received message from " + message.Sender + " re: " + message.Topic);

                if (message.Sender == "Target Scheduler") {
                    if (message.Topic == "TargetScheduler-WaitStart") {
                        DateTimeOffset dto = new DateTimeOffset((DateTime)message.Content);
                        MessageKeys["TS_WaitStart"] = new VariableMessage(dto.ToUnixTimeSeconds(), message.Expiration);
                    } else if (message.Topic == "TargetScheduler-NewTargetStart" || message.Topic == "TargetScheduler-TargetStart") {
                        MessageKeys["TS_TargetName"] = new VariableMessage(message.Content, message.Expiration);
                        Logger.Info("TS_TargetName = " + message.Content);
                        Logger.Info("Expires at " + message.Expiration);
                        if (message.CustomHeaders.TryGetValue("ProjectName", out object p) && p != null) {
                            MessageKeys["TS_ProjectName"] = new VariableMessage((string)p, message.Expiration);
                        }
                        if (message.CustomHeaders.TryGetValue("Rotation", out object rot) && rot != null) {
                            MessageKeys["TS_Target_Rotation"] = new VariableMessage((double)rot, message.Expiration);
                        }
                        if (message.CustomHeaders.TryGetValue("Coordinates", out object coordsObj) && coordsObj != null) {
                            Coordinates coords = (Coordinates)coordsObj;
                            MessageKeys["TS_Target_RA"] = new VariableMessage(coords.RA, message.Expiration);
                            MessageKeys["TS_Target_Dec"] = new VariableMessage(coords.Dec, message.Expiration);
                        }
                    } else {
                        Logger.Info("Message not handled");
                    }
                }

                return Task.CompletedTask;
            }
        }

        // Target Scheduler integration entry point — wires the MessageBroker
        // subscriptions that feed TS_* values into MessageKeys.  Currently no
        // caller in the manifest; will be re-enabled when Tom's v4 plan is set.
        public static void InitMediators(IMessageBroker messageBroker, IProfileService profileService) {
            MessageBroker = messageBroker;
            ProfileService = profileService;
            SequencerPlusSubscriber = new Subscriber();
            MessageBroker.Subscribe("TargetScheduler-WaitStart", SequencerPlusSubscriber);
            MessageBroker.Subscribe("TargetScheduler-TargetStart", SequencerPlusSubscriber);
            MessageBroker.Subscribe("TargetScheduler-NewTargetStart", SequencerPlusSubscriber);
        }
    }
}
