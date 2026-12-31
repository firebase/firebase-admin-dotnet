// Copyright 2018, Google Inc. All rights reserved.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using FirebaseAdmin.Tests;
using FirebaseAdmin.Util;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Http;
using Newtonsoft.Json;
using Xunit;

namespace FirebaseAdmin.Messaging.Tests
{
    public class FirebaseMessagingClientTest
    {
        private static readonly GoogleCredential MockCredential =
            GoogleCredential.FromAccessToken("test-token");

        private static readonly string VersionHeader =
            $"X-Firebase-Client: {FirebaseMessagingClient.ClientVersion}";

        private static readonly string ApiFormatHeader =
            "X-GOOG-API-FORMAT-VERSION: 2";

        [Fact]
        public void NoProjectId()
        {
            var args = new FirebaseMessagingClient.Args()
            {
                ClientFactory = new HttpClientFactory(),
                Credential = null,
            };

            args.ProjectId = null;
            Assert.Throws<ArgumentException>(() => new FirebaseMessagingClient(args));

            args.ProjectId = string.Empty;
            Assert.Throws<ArgumentException>(() => new FirebaseMessagingClient(args));
        }

        [Fact]
        public void NoCredential()
        {
            var args = new FirebaseMessagingClient.Args()
            {
                ClientFactory = new HttpClientFactory(),
                Credential = null,
                ProjectId = "test-project",
            };
            Assert.Throws<ArgumentNullException>(() => new FirebaseMessagingClient(args));
        }

        [Fact]
        public void NoClientFactory()
        {
            var clientFactory = new HttpClientFactory();
            var args = new FirebaseMessagingClient.Args()
            {
                ClientFactory = null,
                Credential = MockCredential,
                ProjectId = "test-project",
            };
            Assert.Throws<ArgumentNullException>(() => new FirebaseMessagingClient(args));
        }

        [Fact]
        public async Task SendAsync()
        {
            var handler = new MockMessageHandler()
            {
                Response = new FirebaseMessagingClient.SingleMessageResponse()
                {
                    Name = "test-response",
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var response = await client.SendAsync(message);

            Assert.Equal("test-response", response);
            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.False(req.ValidateOnly);
            Assert.Equal(1, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendDryRunAsync()
        {
            var handler = new MockMessageHandler()
            {
                Response = new FirebaseMessagingClient.SingleMessageResponse()
                {
                    Name = "test-response",
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var response = await client.SendAsync(message, dryRun: true);

            Assert.Equal("test-response", response);
            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.True(req.ValidateOnly);
            Assert.Equal(1, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsync()
        {
            var handler = new MockMessageHandler()
            {
                GenerateResponse = (incomingRequest) =>
                {
                    string name;
                    if (incomingRequest.Body.Contains("test-fid1"))
                    {
                        name = "projects/fir-adminintegrationtests/messages/8580920590356323124";
                    }
                    else
                    {
                        name = "projects/fir-adminintegrationtests/messages/5903525881088369386";
                    }

                    return new FirebaseMessagingClient.SingleMessageResponse()
                    {
                        Name = name,
                    };
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendEachAsync(new[] { message1, message2 });

            Assert.Equal(2, response.SuccessCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);
            Assert.Equal("projects/fir-adminintegrationtests/messages/5903525881088369386", response.Responses[1].MessageId);
            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsyncWithError()
        {
            // Return a success for `message1` and an error for `message2`
            var handler = new MockMessageHandler()
            {
                GenerateResponse = (incomingRequest) =>
                {
                    string name;
                    if (incomingRequest.Body.Contains("test-fid1"))
                    {
                        name = "projects/fir-adminintegrationtests/messages/8580920590356323124";
                        return new FirebaseMessagingClient.SingleMessageResponse()
                        {
                            Name = name,
                        };
                    }
                    else
                    {
                        return @"{
                                    ""error"": {
                                        ""status"": ""NOT_FOUND"",
                                        ""message"": ""Requested entity was not found."",
                                        ""details"": [
                                            {
                                                ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
                                                ""errorCode"": ""UNREGISTERED""
                                            }
                                        ]
                                    }
                                }";
                    }
                },
                GenerateStatusCode = (incomingRequest) =>
                {
                    if (incomingRequest.Body.Contains("test-fid1"))
                    {
                        return HttpStatusCode.OK;
                    }
                    else
                    {
                        return HttpStatusCode.NotFound;
                    }
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendEachAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.NotFound, exception.ErrorCode);
            Assert.Equal("Requested entity was not found.", exception.Message);
            Assert.Equal(MessagingErrorCode.Unregistered, exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsyncWithTokenError()
        {
            // Return a success for `message1` and an error for `message2`
            var handler = new MockMessageHandler()
            {
                GenerateResponse = (incomingRequest) =>
                {
                    string name;
                    if (incomingRequest.Body.Contains("test-token1"))
                    {
                        name = "projects/fir-adminintegrationtests/messages/8580920590356323124";
                        return new FirebaseMessagingClient.SingleMessageResponse()
                        {
                            Name = name,
                        };
                    }
                    else
                    {
                        return @"{
                                    ""error"": {
                                        ""status"": ""INVALID_ARGUMENT"",
                                        ""message"": ""The registration token is not a valid FCM registration token"",
                                        ""details"": [
                                            {
                                                ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
                                                ""errorCode"": ""UNREGISTERED""
                                            }
                                        ]
                                    }
                                }";
                    }
                },
                GenerateStatusCode = (incomingRequest) =>
                {
                    if (incomingRequest.Body.Contains("test-token1"))
                    {
                        return HttpStatusCode.OK;
                    }
                    else
                    {
                        return HttpStatusCode.BadRequest;
                    }
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token1",
#pragma warning restore CS0618
            };
            var message2 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token2",
#pragma warning restore CS0618
            };

            var response = await client.SendEachAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.InvalidArgument, exception.ErrorCode);
            Assert.Equal("The registration token is not a valid FCM registration token", exception.Message);
            Assert.Equal(MessagingErrorCode.Unregistered, exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsyncWithErrorNoDetail()
        {
            // Return a success for `message1` and an error for `message2`
            var handler = new MockMessageHandler()
            {
                GenerateResponse = (incomingRequest) =>
                {
                    string name;
                    if (incomingRequest.Body.Contains("test-fid1"))
                    {
                        name = "projects/fir-adminintegrationtests/messages/8580920590356323124";
                        return new FirebaseMessagingClient.SingleMessageResponse()
                        {
                            Name = name,
                        };
                    }
                    else
                    {
                        return @"{
                                    ""error"": {
                                        ""status"": ""NOT_FOUND"",
                                        ""message"": ""Requested entity was not found."",
                                    }
                                }";
                    }
                },
                GenerateStatusCode = (incomingRequest) =>
                {
                    if (incomingRequest.Body.Contains("test-fid1"))
                    {
                        return HttpStatusCode.OK;
                    }
                    else
                    {
                        return HttpStatusCode.NotFound;
                    }
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendEachAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.NotFound, exception.ErrorCode);
            Assert.Equal("Requested entity was not found.", exception.Message);
            Assert.Null(exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsyncWithTokenErrorNoDetail()
        {
            // Return a success for `message1` and an error for `message2`
            var handler = new MockMessageHandler()
            {
                GenerateResponse = (incomingRequest) =>
                {
                    string name;
                    if (incomingRequest.Body.Contains("test-token1"))
                    {
                        name = "projects/fir-adminintegrationtests/messages/8580920590356323124";
                        return new FirebaseMessagingClient.SingleMessageResponse()
                        {
                            Name = name,
                        };
                    }
                    else
                    {
                        return @"{
                                    ""error"": {
                                        ""status"": ""INVALID_ARGUMENT"",
                                        ""message"": ""The registration token is not a valid FCM registration token"",
                                    }
                                }";
                    }
                },
                GenerateStatusCode = (incomingRequest) =>
                {
                    if (incomingRequest.Body.Contains("test-token1"))
                    {
                        return HttpStatusCode.OK;
                    }
                    else
                    {
                        return HttpStatusCode.BadRequest;
                    }
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token1",
#pragma warning restore CS0618
            };
            var message2 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token2",
#pragma warning restore CS0618
            };

            var response = await client.SendEachAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.InvalidArgument, exception.ErrorCode);
            Assert.Equal("The registration token is not a valid FCM registration token", exception.Message);
            Assert.Null(exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
        }

        [Fact]
        public async Task SendEachAsyncNullList()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.SendEachAsync(null));
        }

        [Fact]
        public async Task SendEachAsyncWithNoMessages()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);
            await Assert.ThrowsAsync<ArgumentException>(() => client.SendEachAsync(Enumerable.Empty<Message>()));
        }

        [Fact]
        public async Task SendEachAsyncWithTooManyMessages()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);
            var messages = Enumerable.Range(0, 501).Select(_ => new Message { Topic = "test-topic" });
            await Assert.ThrowsAsync<ArgumentException>(() => client.SendEachAsync(messages));
        }

        [Fact]
        public async Task SendAllAsync()
        {
            var rawResponse = @"
--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/8580920590356323124""
}

--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/5903525881088369386""
}

--batch_test-boundary
";
            var handler = new MockMessageHandler()
            {
                Response = rawResponse,
                ApplyHeaders = (_, headers) =>
                {
                    headers.Remove("Content-Type");
                    headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=batch_test-boundary");
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendAllAsync(new[] { message1, message2 });

            Assert.Equal(2, response.SuccessCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);
            Assert.Equal("projects/fir-adminintegrationtests/messages/5903525881088369386", response.Responses[1].MessageId);
            Assert.Equal(1, handler.Calls);

            var userAgent = handler.LastRequestHeaders.UserAgent.First();
            Assert.Equal("fire-admin-dotnet", userAgent.Product.Name);
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, VersionHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, ApiFormatHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, $"X-Goog-Api-Client: {HttpUtils.GetMetricsHeader()}"));
        }

        [Fact]
        public async Task SendAllAsyncWithError()
        {
            var rawResponse = @"
--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/8580920590356323124""
}

--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 404 Not Found
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""error"": {
    ""code"": 404,
    ""message"": ""Requested entity was not found."",
    ""details"": [
        {
            ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
            ""errorCode"": ""UNREGISTERED""
        }
    ],
    ""status"": ""NOT_FOUND""
  }
}

--batch_test-boundary
";
            var handler = new MockMessageHandler()
            {
                Response = rawResponse,
                ApplyHeaders = (_, headers) =>
                {
                    headers.Remove("Content-Type");
                    headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=batch_test-boundary");
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendAllAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.NotFound, exception.ErrorCode);
            Assert.Equal("Requested entity was not found.", exception.Message);
            Assert.Equal(MessagingErrorCode.Unregistered, exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(1, handler.Calls);
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, VersionHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, ApiFormatHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, $"X-Goog-Api-Client: {HttpUtils.GetMetricsHeader()}"));
        }

        [Fact]
        public async Task SendAllAsyncWithTokenError()
        {
            var rawResponse = @"
--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/8580920590356323124""
}

--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 400 Bad Request
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""error"": {
    ""code"": 404,
    ""message"": ""The registration token is not a valid FCM registration token"",
    ""details"": [
        {
            ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
            ""errorCode"": ""UNREGISTERED""
        }
    ],
    ""status"": ""INVALID_ARGUMENT""
  }
}

--batch_test-boundary
";
            var handler = new MockMessageHandler()
            {
                Response = rawResponse,
                ApplyHeaders = (_, headers) =>
                {
                    headers.Remove("Content-Type");
                    headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=batch_test-boundary");
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message1 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token1",
#pragma warning restore CS0618
            };
            var message2 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token2",
#pragma warning restore CS0618
            };

            var response = await client.SendAllAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.InvalidArgument, exception.ErrorCode);
            Assert.Equal("The registration token is not a valid FCM registration token", exception.Message);
            Assert.Equal(MessagingErrorCode.Unregistered, exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(1, handler.Calls);
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, VersionHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, ApiFormatHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, $"X-Goog-Api-Client: {HttpUtils.GetMetricsHeader()}"));
        }

        [Fact]
        public async Task SendAllAsyncWithErrorNoDetail()
        {
            var rawResponse = @"
--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/8580920590356323124""
}

--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 404 Not Found
Content-Type: application/json; charset=UTF-8

{
  ""error"": {
    ""code"": 404,
    ""message"": ""Requested entity was not found."",
    ""status"": ""NOT_FOUND""
  }
}

--batch_test-boundary
";
            var handler = new MockMessageHandler()
            {
                Response = rawResponse,
                ApplyHeaders = (_, headers) =>
                {
                    headers.Remove("Content-Type");
                    headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=batch_test-boundary");
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = new FirebaseMessagingClient(new FirebaseMessagingClient.Args()
            {
                ClientFactory = factory,
                Credential = MockCredential,
                ProjectId = "test-project",
            });
            var message1 = new Message()
            {
                Fid = "test-fid1",
            };
            var message2 = new Message()
            {
                Fid = "test-fid2",
            };

            var response = await client.SendAllAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.NotFound, exception.ErrorCode);
            Assert.Equal("Requested entity was not found.", exception.Message);
            Assert.Null(exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(1, handler.Calls);
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, VersionHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, ApiFormatHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, $"X-Goog-Api-Client: {HttpUtils.GetMetricsHeader()}"));
        }

        [Fact]
        public async Task SendAllAsyncWithTokenErrorNoDetail()
        {
            var rawResponse = @"
--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 200 OK
Content-Type: application/json; charset=UTF-8
Vary: Origin
Vary: X-Origin
Vary: Referer

{
  ""name"": ""projects/fir-adminintegrationtests/messages/8580920590356323124""
}

--batch_test-boundary
Content-Type: application/http
Content-ID: response-

HTTP/1.1 400 Bad Request
Content-Type: application/json; charset=UTF-8

{
  ""error"": {
    ""code"": 404,
    ""message"": ""The registration token is not a valid FCM registration token"",
    ""status"": ""INVALID_ARGUMENT""
  }
}

--batch_test-boundary
";
            var handler = new MockMessageHandler()
            {
                Response = rawResponse,
                ApplyHeaders = (_, headers) =>
                {
                    headers.Remove("Content-Type");
                    headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=batch_test-boundary");
                },
            };
            var factory = new MockHttpClientFactory(handler);
            var client = new FirebaseMessagingClient(new FirebaseMessagingClient.Args()
            {
                ClientFactory = factory,
                Credential = MockCredential,
                ProjectId = "test-project",
            });
            var message1 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token1",
#pragma warning restore CS0618
            };
            var message2 = new Message()
            {
#pragma warning disable CS0618
                Token = "test-token2",
#pragma warning restore CS0618
            };

            var response = await client.SendAllAsync(new[] { message1, message2 });

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Equal("projects/fir-adminintegrationtests/messages/8580920590356323124", response.Responses[0].MessageId);

            var exception = response.Responses[1].Exception;
            Assert.NotNull(exception);
            Assert.Equal(ErrorCode.InvalidArgument, exception.ErrorCode);
            Assert.Equal("The registration token is not a valid FCM registration token", exception.Message);
            Assert.Null(exception.MessagingErrorCode);
            Assert.NotNull(exception.HttpResponse);

            Assert.Equal(1, handler.Calls);
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, VersionHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, ApiFormatHeader));
            Assert.Equal(2, this.CountLinesWithPrefix(handler.LastRequestBody, $"X-Goog-Api-Client: {HttpUtils.GetMetricsHeader()}"));
        }

        [Fact]
        public async Task SendAllAsyncNullList()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.SendAllAsync(null));
        }

        [Fact]
        public async Task SendAllAsyncWithNoMessages()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);
            await Assert.ThrowsAsync<ArgumentException>(() => client.SendAllAsync(Enumerable.Empty<Message>()));
        }

        [Fact]
        public async Task SendAllAsyncWithTooManyMessages()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);
            var messages = Enumerable.Range(0, 501).Select(_ => new Message { Topic = "test-topic" });
            await Assert.ThrowsAsync<ArgumentException>(() => client.SendAllAsync(messages));
        }

        [Fact]
        public async Task HttpErrorAsync()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.InternalServerError,
                Response = @"{
                    ""error"": {
                        ""status"": ""PERMISSION_DENIED"",
                        ""message"": ""test error"",
                        ""details"": [
                            {
                                ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
                                ""errorCode"": ""UNREGISTERED""
                            }
                        ]
                    }
                }",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var ex = await Assert.ThrowsAsync<FirebaseMessagingException>(
                async () => await client.SendAsync(message));

            Assert.Equal(ErrorCode.PermissionDenied, ex.ErrorCode);
            Assert.Equal("test error", ex.Message);
            Assert.Equal(MessagingErrorCode.Unregistered, ex.MessagingErrorCode);
            Assert.NotNull(ex.HttpResponse);

            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(
                handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.False(req.ValidateOnly);
            Assert.Equal(1, handler.Calls);
        }

        [Fact]
        public async Task HttpErrorNoDetailAsync()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.InternalServerError,
                Response = @"{
                    ""error"": {
                        ""status"": ""PERMISSION_DENIED"",
                        ""message"": ""test error""
                    }
                }",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var ex = await Assert.ThrowsAsync<FirebaseMessagingException>(
                async () => await client.SendAsync(message));

            Assert.Equal(ErrorCode.PermissionDenied, ex.ErrorCode);
            Assert.Equal("test error", ex.Message);
            Assert.Null(ex.MessagingErrorCode);
            Assert.NotNull(ex.HttpResponse);

            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(
                handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.False(req.ValidateOnly);
            Assert.Equal(1, handler.Calls);
        }

        [Fact]
        public async Task HttpErrorNonJsonAsync()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.InternalServerError,
                Response = "not json",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var ex = await Assert.ThrowsAsync<FirebaseMessagingException>(
                async () => await client.SendAsync(message));

            Assert.Equal(ErrorCode.Internal, ex.ErrorCode);
            Assert.Equal(
                $"Unexpected HTTP response with status: 500 (InternalServerError){Environment.NewLine}not json",
                ex.Message);
            Assert.Null(ex.MessagingErrorCode);
            Assert.NotNull(ex.HttpResponse);

            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(
                handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.False(req.ValidateOnly);
            Assert.Equal(1, handler.Calls);
        }

        [Fact]
        public async Task Unavailable()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.ServiceUnavailable,
                Response = "ServiceUnavailable",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var ex = await Assert.ThrowsAsync<FirebaseMessagingException>(
                async () => await client.SendAsync(message));

            Assert.Equal(ErrorCode.Unavailable, ex.ErrorCode);
            Assert.Equal(
                $"Unexpected HTTP response with status: 503 (ServiceUnavailable){Environment.NewLine}ServiceUnavailable",
                ex.Message);
            Assert.Null(ex.MessagingErrorCode);
            Assert.NotNull(ex.HttpResponse);
            Assert.Null(ex.InnerException);
            Assert.Equal(5, handler.Calls);
        }

        [Fact]
        public async Task TransportError()
        {
            var handler = new MockMessageHandler()
            {
                Exception = new HttpRequestException("Transport error"),
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);
            var message = new Message()
            {
                Topic = "test-topic",
            };

            var ex = await Assert.ThrowsAsync<FirebaseMessagingException>(
                async () => await client.SendAsync(message));

            Assert.Equal(ErrorCode.Unknown, ex.ErrorCode);
            Assert.Equal(
                "Unknown error while making a remote service call: Transport error",
                ex.Message);
            Assert.Null(ex.MessagingErrorCode);
            Assert.Null(ex.HttpResponse);
            Assert.Same(handler.Exception, ex.InnerException);

            var req = JsonConvert.DeserializeObject<FirebaseMessagingClient.SendRequest>(
                handler.LastRequestBody);
            Assert.Equal("test-topic", req.Message.Topic);
            Assert.False(req.ValidateOnly);
            Assert.Equal(5, handler.Calls);
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_Paginates()
        {
            var handler = new MockMessageHandler()
            {
                Response = new List<string>
                {
                    @"{""topicSubscriptions"":[{""name"":""resource/one"",""topicName"":""one"",""createTime"":""2026-01-15T01:30:15.123456789Z""}],""nextPageToken"":""next+/=?""}",
                    @"{""topicSubscriptions"":[{""topicName"":""two""}]}",
                },
            };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            var result = await client.ListTopicSubscriptionsAsync("fid/with+special?");

            Assert.Equal(2, result.Count);
            Assert.Equal("resource/one", result[0].Name);
            Assert.Equal("one", result[0].TopicName);
            Assert.Equal("2026-01-15T01:30:15.123456789Z", result[0].CreateTime);
            Assert.Equal("two", result[1].TopicName);
            Assert.Null(result[1].Name);
            Assert.Null(result[1].CreateTime);
            Assert.Equal(2, handler.Calls);
            Assert.All(handler.Requests, request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Null(request.Body);
                Assert.Contains("/v1/projects/test-project/registrations/fid%2Fwith%2Bspecial%3F/topicSubscriptions", request.Url.AbsoluteUri);
                this.CheckHeaders(request.Headers);
                this.CheckTopicRequestHttpVersion(request);
            });
            Assert.Equal(string.Empty, handler.Requests[0].Url.Query);
            Assert.Equal("?pageToken=next%2B%2F%3D%3F", handler.Requests[1].Url.Query);
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_SnakeCaseResponse()
        {
            var handler = new MockMessageHandler()
            {
                Response = new List<string>
                {
                    @"{""topic_subscriptions"":[{""topic_name"":""one"",""create_time"":""2026-01-15T01:30:15Z""}],""next_page_token"":""next""}",
                    @"{""topic_subscriptions"":[]}",
                },
            };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            var subscription = Assert.Single(await client.ListTopicSubscriptionsAsync("fid"));

            Assert.Equal("one", subscription.TopicName);
            Assert.Equal("2026-01-15T01:30:15Z", subscription.CreateTime);
            Assert.Equal(2, handler.Calls);
        }

        [Fact]
        public async Task ListTopicSubscriptionsPageAsync_ContinuesFromToken()
        {
            var handler = new MockMessageHandler()
            {
                Response = new List<string>
                {
                    @"{""topicSubscriptions"":[{""name"":""resource/one"",""topicName"":""one"",""createTime"":""2026-01-15T01:30:15.123456789Z""}],""nextPageToken"":""next+/=?""}",
                    @"{""topicSubscriptions"":[{""topicName"":""two""}]}",
                },
            };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            var first = await client.ListTopicSubscriptionsPageAsync("fid", pageSize: 1);
            Assert.Equal(1, handler.Calls);
            Assert.Equal("?pageSize=1", handler.Requests[0].Url.Query);
            var subscription = Assert.Single(first.TopicSubscriptions);
            Assert.Equal("resource/one", subscription.Name);
            Assert.Equal("one", subscription.TopicName);
            Assert.Equal("2026-01-15T01:30:15.123456789Z", subscription.CreateTime);
            Assert.Equal("next+/=?", first.NextPageToken);

            var second = await client.ListTopicSubscriptionsPageAsync("fid", 1, first.NextPageToken);
            Assert.Equal(2, handler.Calls);
            Assert.Equal("?pageSize=1&pageToken=next%2B%2F%3D%3F", handler.Requests[1].Url.Query);
            Assert.Equal("two", Assert.Single(second.TopicSubscriptions).TopicName);
            Assert.Null(second.NextPageToken);
        }

        [Fact]
        public async Task ListTopicSubscriptionsPageAsync_EmptyPageWithNextToken()
        {
            var handler = new MockMessageHandler() { Response = "{\"nextPageToken\":\"next\"}" };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            var page = await client.ListTopicSubscriptionsPageAsync("fid");

            Assert.Empty(page.TopicSubscriptions);
            Assert.Equal("next", page.NextPageToken);
            Assert.Equal(string.Empty, handler.Requests[0].Url.Query);
        }

        [Fact]
        public async Task ListTopicSubscriptionsPageAsync_InvalidPaginationArguments()
        {
            var handler = new MockMessageHandler();
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            await Assert.ThrowsAsync<ArgumentException>(() => client.ListTopicSubscriptionsPageAsync("fid", pageSize: 0));
            await Assert.ThrowsAsync<ArgumentException>(() => client.ListTopicSubscriptionsPageAsync("fid", pageSize: -1));
            await Assert.ThrowsAsync<ArgumentException>(() => client.ListTopicSubscriptionsPageAsync("fid", pageToken: string.Empty));
            Assert.Equal(0, handler.Calls);
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized, ErrorCode.Unauthenticated)]
        [InlineData(HttpStatusCode.Forbidden, ErrorCode.PermissionDenied)]
        [InlineData(HttpStatusCode.NotFound, ErrorCode.NotFound)]
        public async Task ListTopicSubscriptionsPageAsync_HttpErrorWithNullBody(HttpStatusCode status, ErrorCode code)
        {
            var handler = new MockMessageHandler() { StatusCode = status, Response = "null" };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            var error = await Assert.ThrowsAsync<FirebaseMessagingException>(
                () => client.ListTopicSubscriptionsPageAsync("fid"));

            Assert.Equal(code, error.ErrorCode);
            Assert.Equal(status, error.HttpResponse.StatusCode);
        }

        [Fact]
        public async Task ListTopicSubscriptionsPageAsync_Cancellation()
        {
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var handler = new MockMessageHandler();
                var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => client.ListTopicSubscriptionsPageAsync("fid", cancellationToken: cts.Token));
                Assert.Equal(0, handler.Calls);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"topic_subscriptions\":[]}")]
        public async Task ListTopicSubscriptionsAsync_Empty(string json)
        {
            var handler = new MockMessageHandler() { Response = json };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            Assert.Empty(await client.ListTopicSubscriptionsAsync("fid"));
            Assert.Equal(1, handler.Calls);
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_InvalidArguments()
        {
            var handler = new MockMessageHandler();
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.ListTopicSubscriptionsAsync(null));
            foreach (var id in new[] { string.Empty, "  ", ".", ".." })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => client.ListTopicSubscriptionsAsync(id));
            }

            Assert.Equal(0, handler.Calls);
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{\"topic_subscriptions\":[null]}")]
        [InlineData("{\"topic_subscriptions\":[{}]}")]
        [InlineData("{\"topic_subscriptions\":\"not a list\"}")]
        public async Task ListTopicSubscriptionsAsync_InvalidResponse(string json)
        {
            var client = this.CreateMessagingClient(new MockHttpClientFactory(new MockMessageHandler() { Response = json }));
            await Assert.ThrowsAsync<FirebaseMessagingException>(() => client.ListTopicSubscriptionsAsync("fid"));
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_RepeatedPageToken()
        {
            var handler = new MockMessageHandler() { Response = "{\"next_page_token\":\"repeat\"}" };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));
            await Assert.ThrowsAsync<FirebaseMessagingException>(() => client.ListTopicSubscriptionsAsync("fid"));
            Assert.Equal(2, handler.Calls);
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_SubsequentPageError()
        {
            var handler = new MockMessageHandler()
            {
                GenerateStatusCode = request => string.IsNullOrEmpty(request.Url.Query) ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                GenerateResponse = request => string.IsNullOrEmpty(request.Url.Query)
                    ? "{\"topic_subscriptions\":[{\"topic_name\":\"one\"}],\"next_page_token\":\"next\"}"
                    : "{\"error\":{\"status\":\"PERMISSION_DENIED\",\"message\":\"Denied\"}}",
            };
            var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));
            var exception = await Assert.ThrowsAsync<FirebaseMessagingException>(() => client.ListTopicSubscriptionsAsync("fid"));
            Assert.Equal(ErrorCode.PermissionDenied, exception.ErrorCode);
            Assert.Equal(2, handler.Calls);
        }

        [Fact]
        public async Task ListTopicSubscriptionsAsync_CancellationBetweenPages()
        {
            using (var cts = new CancellationTokenSource())
            {
                var handler = new MockMessageHandler()
                {
                    GenerateResponse = request =>
                    {
                        cts.Cancel();
                        return "{\"next_page_token\":\"next\"}";
                    },
                };
                var client = this.CreateMessagingClient(new MockHttpClientFactory(handler));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ListTopicSubscriptionsAsync("fid", cts.Token));
                Assert.Equal(1, handler.Calls);
            }
        }

        [Fact]
        public async Task SubscribeToTopicAsync()
        {
            var handler = new MockMessageHandler()
            {
                Response = "{}",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            var response = await client.SubscribeToTopicAsync(new[] { "token1", "token2" }, "test-topic");

            Assert.Equal(2, response.SuccessCount);
            Assert.Equal(0, response.FailureCount);
            Assert.Empty(response.Errors);
            Assert.Equal(2, handler.Calls);
            this.CheckHeaders(handler.LastRequestHeaders);
            Assert.All(handler.Requests, this.CheckTopicRequestHttpVersion);
        }

        [Fact]
        public async Task SubscribeToTopicAsync_409AlreadyExists()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.Conflict,
                Response = @"{
                    ""error"": {
                        ""status"": ""ALREADY_EXISTS"",
                        ""message"": ""Already subscribed.""
                    }
                }",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            var response = await client.SubscribeToTopicAsync(new[] { "token1" }, "test-topic");

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(0, response.FailureCount);
            Assert.Empty(response.Errors);
        }

        [Fact]
        public async Task UnsubscribeFromTopicAsync()
        {
            var handler = new MockMessageHandler()
            {
                Response = "{}",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            var response = await client.UnsubscribeFromTopicAsync(new[] { "token1" }, "test-topic");

            Assert.Equal(1, response.SuccessCount);
            Assert.Equal(0, response.FailureCount);
            Assert.Empty(response.Errors);
            Assert.Contains("/v1/projects/test-project/registrations/token1/topicSubscriptions/test-topic?allow_missing=true", handler.Requests.Last().Url.ToString());
            this.CheckTopicRequestHttpVersion(handler.Requests.Last());
        }

        [Fact]
        public async Task UnsubscribeFromTopicAsync_404NotFound()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.NotFound,
                Response = @"{
                    ""error"": {
                        ""status"": ""NOT_FOUND"",
                        ""message"": ""Not found.""
                    }
                }",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            var response = await client.UnsubscribeFromTopicAsync(new[] { "token1" }, "test-topic");

            Assert.Equal(0, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Single(response.Errors);
            Assert.Equal(0, response.Errors[0].Index);
            Assert.Equal("registration-token-not-registered", response.Errors[0].Reason);
        }

        [Fact]
        public async Task TopicManagement_FcmErrorDetails()
        {
            var handler = new MockMessageHandler()
            {
                StatusCode = HttpStatusCode.NotFound,
                Response = @"{
                    ""error"": {
                        ""status"": ""NOT_FOUND"",
                        ""message"": ""Requested entity was not found."",
                        ""details"": [
                            {
                                ""@type"": ""type.googleapis.com/google.firebase.fcm.v1.FcmError"",
                                ""errorCode"": ""UNREGISTERED""
                            }
                        ]
                    }
                }",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            var response = await client.SubscribeToTopicAsync(new[] { "token1" }, "test-topic");

            Assert.Equal(0, response.SuccessCount);
            Assert.Equal(1, response.FailureCount);
            Assert.Single(response.Errors);
            Assert.Equal(0, response.Errors[0].Index);
            Assert.Equal("unregistered", response.Errors[0].Reason);
        }

        [Fact]
        public async Task TopicManagement_InvalidArguments()
        {
            var factory = new MockHttpClientFactory(new MockMessageHandler());
            var client = this.CreateMessagingClient(factory);

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.SubscribeToTopicAsync(null, "topic"));
            await Assert.ThrowsAsync<ArgumentException>(() => client.SubscribeToTopicAsync(new string[0], "topic"));
            await Assert.ThrowsAsync<ArgumentException>(() => client.SubscribeToTopicAsync(new[] { string.Empty }, "topic"));
            await Assert.ThrowsAsync<ArgumentException>(() => client.SubscribeToTopicAsync(new[] { "token" }, string.Empty));
            await Assert.ThrowsAsync<ArgumentException>(() => client.SubscribeToTopicAsync(new[] { "token" }, "invalid topic name with spaces!"));
        }

        [Fact]
        public async Task TopicManagement_Cancellation()
        {
            var handler = new MockMessageHandler()
            {
                Response = "{}",
            };
            var factory = new MockHttpClientFactory(handler);
            var client = this.CreateMessagingClient(factory);

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => client.SubscribeToTopicAsync(new[] { "token1" }, "test-topic", cts.Token));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => client.UnsubscribeFromTopicAsync(new[] { "token1" }, "test-topic", cts.Token));
            }
        }

        private FirebaseMessagingClient CreateMessagingClient(HttpClientFactory factory)
        {
            return new FirebaseMessagingClient(new FirebaseMessagingClient.Args()
            {
                ClientFactory = factory,
                Credential = MockCredential,
                ProjectId = "test-project",
                RetryOptions = RetryOptions.NoBackOff,
            });
        }

        private void CheckHeaders(HttpRequestHeaders header)
        {
            var versionHeader = header.GetValues("X-Firebase-Client").First();
            Assert.Equal(FirebaseMessagingClient.ClientVersion, versionHeader);

            var apiFormatHeader = header.GetValues("X-GOOG-API-FORMAT-VERSION").First();
            Assert.Equal("2", apiFormatHeader);

            var metricsHeader = header.GetValues("X-Goog-Api-Client").First();
            Assert.Equal(HttpUtils.GetMetricsHeader(), metricsHeader);
        }

        private void CheckTopicRequestHttpVersion(MockMessageHandler.IncomingRequest request)
        {
#if NET6_0_OR_GREATER
            Assert.Equal(HttpVersion.Version20, request.Version);
            Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, request.VersionPolicy);
#else
            Assert.Equal(HttpVersion.Version11, request.Version);
#endif
        }

        private int CountLinesWithPrefix(string body, string linePrefix)
        {
            return body.Split('\n').Count((line) => line.StartsWith(linePrefix));
        }
    }
}
